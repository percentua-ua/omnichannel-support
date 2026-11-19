using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace SupportHub.Infrastructure.Channels.Instagram;

/// <summary>Sender names for incoming messages, cached for 24 hours (CHN-042).</summary>
public sealed class InstagramProfiles(InstagramClient client, TimeProvider clock, ILogger<InstagramProfiles> logger)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);
    private readonly ConcurrentDictionary<string, (InstagramProfile Profile, DateTimeOffset FetchedAt)> _cache = new();

    /// <returns>The profile, or null when the lookup failed (the message is still ingested).</returns>
    public async Task<InstagramProfile?> GetAsync(string igsid, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(igsid, out var cached) && clock.GetUtcNow() - cached.FetchedAt < CacheDuration)
        {
            return cached.Profile;
        }
        try
        {
            var profile = await client.GetProfileAsync(igsid, cancellationToken);
            _cache[igsid] = (profile, clock.GetUtcNow());
            return profile;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Instagram profile lookup for {Igsid} failed: {Error}", igsid, ex.Message);
            return null;
        }
    }
}
