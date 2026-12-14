namespace SupportHub.Api.Observability;

/// <summary>Where metrics go (NFR-011): OTLP over HTTP/protobuf, e.g. Prometheus's OTLP receiver. Off while <see cref="OtlpEndpoint"/> is empty.</summary>
public sealed class MetricsOptions
{
    public const string SectionName = "Metrics";

    public string OtlpEndpoint { get; set; } = "";

    public int ExportIntervalSeconds { get; set; } = 15;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(OtlpEndpoint);
}
