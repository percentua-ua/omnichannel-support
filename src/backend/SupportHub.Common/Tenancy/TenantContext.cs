using System.Diagnostics.CodeAnalysis;

namespace SupportHub.Common.Tenancy;

/// <summary>A configured tenant. <see cref="IconSvg"/> is read once at startup.</summary>
/// <param name="PromptsFile">Full path of the tenant's prompt overrides, if it has any.</param>
public sealed record TenantInfo(string Id, string Name, string Description, string Database, string? IconSvg = null, string? PromptsFile = null);

/// <summary>
/// The tenant the current request, job or loop works for (ADR 0014). Backed by an <see cref="AsyncLocal{T}"/>, so it
/// flows into awaited calls and <see cref="Task.Run(Action)"/>. There is no default tenant: reading
/// <see cref="Current"/> outside a tenant throws instead of silently using some tenant's data.
/// </summary>
public interface ITenantContext
{
    /// <exception cref="InvalidOperationException">No tenant was entered.</exception>
    TenantInfo Current { get; }

    /// <summary>Only where "no tenant" is a normal case (telemetry, building HTTP pipelines); data access uses <see cref="Current"/>.</summary>
    bool TryGetCurrent([NotNullWhen(true)] out TenantInfo? tenant);

    /// <summary>Makes <paramref name="tenant"/> current until the returned scope is disposed.</summary>
    IDisposable Enter(TenantInfo tenant);
}

public sealed class TenantContext : ITenantContext
{
    private readonly AsyncLocal<TenantInfo?> _current = new();

    public TenantInfo Current => _current.Value ?? throw new InvalidOperationException("No current tenant");

    public bool TryGetCurrent([NotNullWhen(true)] out TenantInfo? tenant)
    {
        tenant = _current.Value;
        return tenant is not null;
    }

    public IDisposable Enter(TenantInfo tenant)
    {
        var scope = new Scope(this, _current.Value);
        _current.Value = tenant;
        return scope;
    }

    private sealed class Scope(TenantContext owner, TenantInfo? previous) : IDisposable
    {
        public void Dispose() => owner._current.Value = previous;
    }
}
