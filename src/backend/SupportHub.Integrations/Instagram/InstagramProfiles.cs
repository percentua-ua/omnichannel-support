using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Tenancy;

namespace SupportHub.Integrations.Instagram;

/// <summary>Sender names for incoming messages, cached per tenant for 24 hours (CHN-042).</summary>
public sealed class InstagramProfiles(InstagramClient client, ITenantContext tenantContext, TimeProvider clock, ILogger<InstagramProfiles> logger)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    private readonly ConcurrentDictionary<(string TenantId, string Igsid), (InstagramProfile Profile, DateTimeOffset FetchedAt)> _cache = new();

    /// <returns>The profile, or null when the lookup failed (the message is still ingested).</returns>
    public async Task<InstagramProfile?> GetAsync(string igsid, CancellationToken cancellationToken)
    {
        var key = (tenantContext.Current.Id, igsid);
        if (_cache.TryGetValue(key, out var cached) && clock.GetUtcNow() - cached.FetchedAt < CacheDuration)
        {
            return cached.Profile;
        }
        try
        {
            var profile = await client.GetProfileAsync(igsid, cancellationToken);
            _cache[key] = (profile, clock.GetUtcNow());
            return profile;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Instagram profile lookup for {Igsid} failed: {Error}", igsid, ex.Message);
            return null;
        }
    }
}
