using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using SupportHub.Infrastructure.Observability;

namespace SupportHub.Api.Observability;

/// <summary>
/// Logs and traces, configured from appsettings (ADR 0011):
/// <list type="bullet">
/// <item>Logs: Serilog (section <c>Serilog</c>) writes ECS log documents straight to Elasticsearch with
/// <c>Elastic.Serilog.Sinks</c>. Each line carries the current trace and span id (<c>trace.id</c>, <c>span.id</c>).</item>
/// <item>Traces: OpenTelemetry (section <c>Tracing</c>) records requests, outgoing HTTP calls and SupportHub's own
/// spans and sends them over OTLP to Grafana Tempo.</item>
/// </list>
/// </summary>
internal static class ObservabilityExtensions
{
    public static WebApplicationBuilder AddSupportHubObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((services, logger) => logger
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services));

        var tracing = builder.Configuration.GetSection(TracingOptions.SectionName).Get<TracingOptions>() ?? new();
        if (!tracing.IsEnabled)
        {
            return builder;
        }

        var endpoint = new Uri(tracing.OtlpEndpoint);
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(tracing.ServiceName)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithTracing(traces => traces
                .AddSource(Telemetry.SourceName)
                .AddAspNetCoreInstrumentation(options =>
                {
                    // Trace what changes state: every webhook (incl. Meta's GET verification) and every non-GET API
                    // call. The admin UI's read polling, health probes, static files and SignalR would drown the rest.
                    options.Filter = context =>
                        context.Request.Path.StartsWithSegments("/webhooks")
                        || (context.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method));
                })
                // Serilog's own bulk calls to Elasticsearch are not traced (they are infrastructure, not app work).
                .AddHttpClientInstrumentation(options => options.FilterHttpRequestMessage = request =>
                    request.RequestUri is not { } uri || !tracing.IsIgnoredHost(uri))
                .AddOtlpExporter(options => options.Endpoint = endpoint));

        return builder;
    }
}

/// <summary>Where traces go (ADR 0011). Tracing is off while <see cref="OtlpEndpoint"/> is empty.</summary>
public sealed class TracingOptions
{
    public const string SectionName = "Tracing";

    /// <summary>Tempo's OTLP/gRPC endpoint, e.g. <c>http://localhost:4317</c>.</summary>
    public string OtlpEndpoint { get; set; } = "";

    public string ServiceName { get; set; } = "SupportHub";

    /// <summary>Hosts whose outgoing HTTP calls are not traced (e.g. Elasticsearch, written to by Serilog).</summary>
    public List<string> IgnoredHosts { get; set; } = [];

    public bool IsEnabled => !string.IsNullOrWhiteSpace(OtlpEndpoint);

    internal bool IsIgnoredHost(Uri uri) =>
        IgnoredHosts.Exists(host => string.Equals(host, uri.Authority, StringComparison.OrdinalIgnoreCase)
                                    || string.Equals(host, uri.Host, StringComparison.OrdinalIgnoreCase));
}
