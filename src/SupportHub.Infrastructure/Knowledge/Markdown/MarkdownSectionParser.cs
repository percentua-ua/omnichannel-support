using System.Text;
using System.Text.RegularExpressions;
using SupportHub.Core.Knowledge;

namespace SupportHub.Infrastructure.Knowledge.Markdown;

public sealed record MarkdownDocument(string? Title, IReadOnlyList<DocumentSection> Sections);

/// <summary>
/// Splits Markdown into heading-scoped sections. The first <c># H1</c> becomes the document title;
/// headings inside fenced code blocks are ignored.
/// </summary>
internal static partial class MarkdownSectionParser
{
    public static MarkdownDocument Parse(string markdown)
    {
        string? title = null;
        var headings = new List<(int Level, string Text)>();
        var sections = new List<DocumentSection>();
        var body = new StringBuilder();
        var inFence = false;

        void Flush()
        {
            var text = string.Join('\n', body.ToString().Split('\n').Select(l => l.TrimEnd())).Trim('\n', ' ');
            if (text.Length > 0)
            {
                sections.Add(new DocumentSection(headings.Select(h => h.Text).ToList(), text));
            }
            body.Clear();
        }

        foreach (var rawLine in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            if (FenceRegex().IsMatch(rawLine))
            {
                inFence = !inFence;
                body.Append(rawLine).Append('\n');
                continue;
            }

            var heading = inFence ? null : HeadingRegex().Match(rawLine);
            if (heading is not { Success: true })
            {
                body.Append(rawLine).Append('\n');
                continue;
            }

            Flush();
            var level = heading.Groups["hashes"].Length;
            var text = heading.Groups["text"].Value.Trim();
            if (level == 1 && title is null)
            {
                title = text;
                headings.Clear();
                continue;
            }

            headings.RemoveAll(h => h.Level >= level);
            headings.Add((level, text));
        }

        Flush();
        return new MarkdownDocument(title, sections);
    }

    [GeneratedRegex(@"^ {0,3}(?<hashes>#{1,6})\s+(?<text>.+?)\s*#*\s*$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^ {0,3}(```|~~~)")]
    private static partial Regex FenceRegex();
}
