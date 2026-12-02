using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.WhatsApp;

/// <summary>
/// Approved templates of the current tenant's WhatsApp Business Account, cached for 10 minutes per tenant (CHN-034).
/// No lock: two calls on a cold cache may both fetch, and the last one wins.
/// </summary>
public sealed class WhatsAppTemplateCatalog(
    WhatsAppClient client, IOptions<WhatsAppOptions> options, ITenantContext tenantContext, TimeProvider clock) : IMessageTemplateCatalog
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, (DateTimeOffset FetchedAt, IReadOnlyList<ApprovedTemplate> Templates)> _cache = new();

    public async Task<IReadOnlyList<ApprovedTemplate>> GetApprovedAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsEnabled)
        {
            return [];
        }

        var tenantId = tenantContext.Current.Id;
        if (_cache.TryGetValue(tenantId, out var cached) && clock.GetUtcNow() - cached.FetchedAt < CacheDuration)
        {
            return cached.Templates;
        }
        var templates = await client.ListApprovedTemplatesAsync(cancellationToken);
        _cache[tenantId] = (clock.GetUtcNow(), templates);
        return templates;
    }

    public async Task<ApprovedTemplate?> FindAsync(string name, string language, CancellationToken cancellationToken) =>
        (await GetApprovedAsync(cancellationToken)).FirstOrDefault(t => t.Name == name && t.Language == language);
}
