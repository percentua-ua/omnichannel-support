namespace SupportHub.Api.Observability;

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
