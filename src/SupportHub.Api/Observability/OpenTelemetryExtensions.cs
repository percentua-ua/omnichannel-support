using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using SupportHub.Infrastructure.Observability;

namespace SupportHub.Api.Observability;

internal static class OpenTelemetryExtensions
{
    /// <summary>
    /// Exports <see cref="ILogger"/> records and traces over OTLP/gRPC when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set.
    /// Log records written inside a span carry its trace and span id, which is what correlates them in the backend.
    /// </summary>
    public static WebApplicationBuilder AddSupportHubTelemetry(this WebApplicationBuilder builder)
    {
        var endpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]
            ?? Environment.GetEnvironmentVariable("OTEL_EXPORTER_OTLP_ENDPOINT");
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return builder;
        }

        var serviceName = builder.Configuration["OTEL_SERVICE_NAME"]
            ?? Environment.GetEnvironmentVariable("OTEL_SERVICE_NAME")
            ?? builder.Environment.ApplicationName;

        builder.Services.Configure<OpenTelemetryLoggerOptions>(options =>
        {
            options.IncludeFormattedMessage = true;
            options.IncludeScopes = true;
            options.ParseStateValues = true;
        });

        void Otlp(OtlpExporterOptions options)
        {
            options.Endpoint = new Uri(endpoint);
            options.Protocol = OtlpExportProtocol.Grpc;
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName)
                .AddAttributes([new("deployment.environment.name", builder.Environment.EnvironmentName)]))
            .WithLogging(logging => logging.AddOtlpExporter(Otlp))
            .WithTracing(tracing => tracing
                .AddSource(Telemetry.SourceName)
                .AddAspNetCoreInstrumentation(options =>
                {
                    // Trace what changes state: every webhook and every non-GET API call. The admin UI's read
                    // polling, health probes, static files and the SignalR connection would drown the real work.
                    options.Filter = context =>
                        context.Request.Path.StartsWithSegments("/webhooks")
                        || (context.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(context.Request.Method));
                })
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(Otlp));

        return builder;
    }
}
