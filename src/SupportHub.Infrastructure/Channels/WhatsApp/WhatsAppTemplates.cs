using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace SupportHub.Infrastructure.Channels.WhatsApp;

/// <summary>An approved message template; only numbered body parameters (<c>{{1}}</c>, <c>{{2}}</c>, …) are supported.</summary>
public sealed partial record WhatsAppTemplate(string Name, string Language, string Body)
{
    public int ParameterCount => Placeholder().Matches(Body).Select(m => m.Groups[1].Value).Distinct().Count();

    /// <summary>The body with <c>{{n}}</c> replaced by the n-th parameter (CHN-065).</summary>
    public string Render(IReadOnlyList<string> parameters) =>
        Placeholder().Replace(Body, m =>
        {
            var index = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
            return index >= 0 && index < parameters.Count ? parameters[index] : m.Value;
        });

    [GeneratedRegex(@"\{\{\s*(\d+)\s*\}\}")]
    private static partial Regex Placeholder();
}

/// <summary>Approved templates of the WhatsApp Business Account, cached for 10 minutes (CHN-034).</summary>
public sealed class WhatsAppTemplateCatalog(WhatsAppClient client, IOptions<WhatsAppOptions> options, TimeProvider clock) : IDisposable
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private (DateTimeOffset FetchedAt, IReadOnlyList<WhatsAppTemplate> Templates)? _cache;

    public async Task<IReadOnlyList<WhatsAppTemplate>> GetApprovedAsync(CancellationToken cancellationToken)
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

    public async Task<WhatsAppTemplate?> FindAsync(string name, string language, CancellationToken cancellationToken) =>
        (await GetApprovedAsync(cancellationToken)).FirstOrDefault(t => t.Name == name && t.Language == language);
}
