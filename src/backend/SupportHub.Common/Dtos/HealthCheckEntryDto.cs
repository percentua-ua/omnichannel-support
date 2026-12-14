namespace SupportHub.Common.Dtos;

/// <summary>One readiness check: its name and <c>Healthy</c>, <c>Degraded</c> or <c>Unhealthy</c>; never error details.</summary>
public sealed record HealthCheckEntryDto(string Name, string Status);
