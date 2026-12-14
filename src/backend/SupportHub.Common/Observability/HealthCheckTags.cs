namespace SupportHub.Common.Observability;

/// <summary>Tags that group health checks into probes (NFR-010).</summary>
public static class HealthCheckTags
{
    /// <summary>Checks behind <c>GET /health/ready</c>: the dependencies the API cannot serve without.</summary>
    public const string Ready = "ready";
}
