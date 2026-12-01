using System.Globalization;
using System.Text.RegularExpressions;

namespace SupportHub.Core.Integrations;

/// <summary>An approved message template; only numbered body parameters (<c>{{1}}</c>, <c>{{2}}</c>, …) are supported.</summary>
public sealed partial record ApprovedTemplate(string Name, string Language, string Body)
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

/// <summary>Templates that can be sent outside the free-form reply window (WhatsApp, CHN-065).</summary>
public interface IMessageTemplateCatalog
{
    /// <summary>Empty when the channel with templates is not configured.</summary>
    Task<IReadOnlyList<ApprovedTemplate>> GetApprovedAsync(CancellationToken cancellationToken);

    Task<ApprovedTemplate?> FindAsync(string name, string language, CancellationToken cancellationToken);
}
