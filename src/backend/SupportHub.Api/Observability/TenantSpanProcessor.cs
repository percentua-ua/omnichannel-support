using System.Diagnostics;
using OpenTelemetry;
using SupportHub.Common.Tenancy;

namespace SupportHub.Api.Observability;

/// <summary><c>supporthub.tenant</c> on every span started inside a tenant.</summary>
internal sealed class TenantSpanProcessor(ITenantContext tenantContext) : BaseProcessor<Activity>
{
    public const string TenantTag = "supporthub.tenant";

    public override void OnStart(Activity data)
    {
        if (tenantContext.TryGetCurrent(out var tenant))
        {
            data.SetTag(TenantTag, tenant.Id);
        }
    }
}
