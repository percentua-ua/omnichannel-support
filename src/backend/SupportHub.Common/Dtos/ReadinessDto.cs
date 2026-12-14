namespace SupportHub.Common.Dtos;

/// <summary>The answer of <c>GET /health/ready</c> (NFR-010).</summary>
public sealed record ReadinessDto(string Status, IReadOnlyList<HealthCheckEntryDto> Checks);
