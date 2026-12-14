using Serilog.Core;
using Serilog.Events;
using SupportHub.Common.Tenancy;

namespace SupportHub.Api.Observability;

/// <summary><c>TenantId</c> on every log entry written inside a tenant.</summary>
internal sealed class TenantLogEnricher(ITenantContext tenantContext) : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        if (tenantContext.TryGetCurrent(out var tenant))
        {
            logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty("TenantId", tenant.Id));
        }
    }
}
