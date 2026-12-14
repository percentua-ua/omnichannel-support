using MongoDB.Driver;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Core;
using SupportHub.Common.Helpers;
using SupportHub.Common.Observability;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Api.Observability;

/// <summary>
/// Logs and traces, configured from appsettings (ADR 0011):
/// <list type="bullet">
/// <item>Logs: Serilog (section <c>Serilog</c>) writes ECS log documents straight to Elasticsearch with
/// <c>Elastic.Serilog.Sinks</c>. Each line carries the current trace and span id (<c>trace.id</c>, <c>span.id</c>).</item>
/// <item>Traces: OpenTelemetry (section <c>Tracing</c>) records requests, outgoing HTTP calls and SupportHub's own
/// spans, including MongoDB commands without their text (NFR-009), and sends them over OTLP to Grafana Tempo.</item>
/// <item>Metrics: OpenTelemetry (section <c>Metrics</c>) records MongoDB load (NFR-011) and sends it over OTLP
/// (HTTP/protobuf) to Prometheus, the long-term metrics store.</item>
/// <item>Both carry the current tenant: log property <c>TenantId</c>, span attribute <c>supporthub.tenant</c>.</item>
/// </list>
/// </summary>
internal static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddSupportHubObservability(this WebApplicationBuilder builder)
    {
        // ReadFrom.Services picks up enrichers registered in the container.
        builder.Services.AddSingleton<ILogEventEnricher, TenantLogEnricher>();
        builder.Services.AddSingleton<ILogEventEnricher, AccessTokenLogMasker>();
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services));

        var tracing = builder.Configuration.GetSection(TracingOptions.SectionName).Get<TracingOptions>() ?? new();
        var metrics = builder.Configuration.GetSection(MetricsOptions.SectionName).Get<MetricsOptions>() ?? new();
        if (!tracing.IsEnabled && !metrics.IsEnabled)
        {
            return builder;
        }

        var openTelemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(tracing.ServiceName)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]));
        if (tracing.IsEnabled)
        {
            openTelemetry.WithTracing(traces => ConfigureTracing(traces, tracing));
        }
        if (metrics.IsEnabled)
        {
            var endpoint = new Uri(metrics.OtlpEndpoint);
            openTelemetry.WithMetrics(meters => meters
                .AddMeter(MongoMetrics.MeterName)
                .AddOtlpExporter((exporter, reader) =>
                {
                    exporter.Endpoint = endpoint;
                    exporter.Protocol = OtlpExportProtocol.HttpProtobuf;
                    reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = metrics.ExportIntervalSeconds * 1000;
                }));
        }

        return builder;
    }

    private static void ConfigureTracing(TracerProviderBuilder traces, TracingOptions tracing) => traces
        .AddSource(Telemetry.SourceName)
        // NFR-009: the driver's command spans (no command text, see MongoClientFactory), only under the app's own spans.
        .AddSource(MongoTelemetry.ActivitySourceName)
        .AddProcessor(new MongoRootSpanFilter())
        .AddProcessor(services => new TenantSpanProcessor(services.GetRequiredService<ITenantContext>()))
        .AddAspNetCoreInstrumentation(options =>
        {
            // Trace what changes state: every webhook (incl. Meta's GET verification) and every non-GET API
            // call. The admin UI's read polling, health probes, static files and SignalR would drown the rest.
            options.Filter = context =>
                context.Request.Path.StartsWithSegments("/webhooks")
                || (context.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method));
            // AUTH-009: /hubs is filtered out above, and the query is redacted by default; never let a token through anyway.
            options.EnrichWithHttpRequest = (activity, _) =>
            {
                if (activity.GetTagItem("url.query") is string query)
                {
                    activity.SetTag("url.query", PiiMasker.MaskAccessTokens(query));
                }
            };
        })
        // Serilog's own bulk calls to Elasticsearch are not traced (they are infrastructure, not app work).
        .AddHttpClientInstrumentation(options => options.FilterHttpRequestMessage = request =>
            request.RequestUri is not { } uri || !tracing.IsIgnoredHost(uri))
        .AddOtlpExporter(options => options.Endpoint = new Uri(tracing.OtlpEndpoint));
}
