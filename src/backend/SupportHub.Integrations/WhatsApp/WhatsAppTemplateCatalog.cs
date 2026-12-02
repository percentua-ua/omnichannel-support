using Microsoft.Extensions.Options;
using SupportHub.Core.Integrations;

namespace SupportHub.Integrations.WhatsApp;

/// <summary>Approved templates of the WhatsApp Business Account, cached for 10 minutes (CHN-034).</summary>
public sealed class WhatsAppTemplateCatalog(WhatsAppClient client, IOptions<WhatsAppOptions> options, TimeProvider clock) : IMessageTemplateCatalog, IDisposable
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private (DateTimeOffset FetchedAt, IReadOnlyList<ApprovedTemplate> Templates)? _cache;

    public async Task<IReadOnlyList<ApprovedTemplate>> GetApprovedAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.IsEnabled)
        {
            return [];
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_cache is { } cached && clock.GetUtcNow() - cached.FetchedAt < CacheDuration)
            {
                return cached.Templates;
            }
            var templates = await client.ListApprovedTemplatesAsync(cancellationToken);
            _cache = (clock.GetUtcNow(), templates);
            return templates;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    public async Task<ApprovedTemplate?> FindAsync(string name, string language, CancellationToken cancellationToken) =>
        (await GetApprovedAsync(cancellationToken)).FirstOrDefault(t => t.Name == name && t.Language == language);
}
