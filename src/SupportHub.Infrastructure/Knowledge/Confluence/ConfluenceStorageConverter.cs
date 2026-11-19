using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using SupportHub.Core.Knowledge;

namespace SupportHub.Infrastructure.Knowledge.Confluence;

/// <summary>Converts Confluence storage format (XHTML with <c>ac:</c>/<c>ri:</c> elements) into heading-scoped plain-text sections.</summary>
internal static partial class ConfluenceStorageConverter
{
    private static readonly HashSet<string> SkippedMacros = new(StringComparer.OrdinalIgnoreCase)
    {
        "toc", "children", "pagetree", "recently-updated", "contentbylabel", "attachments",
        "jira", "include", "excerpt-include", "livesearch", "gallery", "roadmap", "status"
    };

    private static readonly HashSet<string> SkippedElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "ac:parameter", "ac:image", "ac:placeholder", "script", "style"
    };

    private static readonly HashSet<string> BlockElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "div", "pre", "blockquote", "ul", "ol", "table", "tbody", "thead", "hr",
        "ac:rich-text-body", "ac:plain-text-body", "ac:task-list", "ac:task", "ac:layout", "ac:layout-section", "ac:layout-cell"
    };

    public static IReadOnlyList<DocumentSection> ToSections(string storageXhtml)
    {
        var document = new HtmlParser().ParseDocument($"<html><body>{storageXhtml}</body></html>");
        var builder = new SectionBuilder();
        foreach (var node in document.Body!.ChildNodes)
        {
            Visit(node, builder);
        }
        return builder.Complete();
    }

    private static void Visit(INode node, SectionBuilder builder)
    {
        switch (node)
        {
            case IText text:
                builder.AppendInline(text.Data);
                return;

            case IComment comment when comment.Data.StartsWith("[CDATA[", StringComparison.Ordinal):
                // The HTML parser turns CDATA (code macro bodies) into comments.
                var cdata = comment.Data["[CDATA[".Length..];
                builder.AppendPreformatted(cdata.EndsWith("]]", StringComparison.Ordinal) ? cdata[..^2] : cdata);
                return;

            case IElement element:
                VisitElement(element, builder);
                return;
        }
    }

    private static void VisitElement(IElement element, SectionBuilder builder)
    {
        var name = element.LocalName;
        if (SkippedElements.Contains(name))
        {
            return;
        }

        if (HeadingLevel(name) is { } level)
        {
            builder.StartSection(level, Collapse(element.TextContent));
            return;
        }

        if (name.Equals("ac:structured-macro", StringComparison.OrdinalIgnoreCase)
            && SkippedMacros.Contains(element.GetAttribute("ac:name") ?? ""))
        {
            return;
        }

        switch (name)
        {
            case "br":
                builder.NewLine();
                return;
            case "li":
                builder.NewLine();
                builder.AppendInline("- ");
                VisitChildren(element, builder);
                builder.NewLine();
                return;
            case "tr":
                builder.NewLine();
                var first = true;
                foreach (var cell in element.Children.Where(c => c.LocalName is "td" or "th"))
                {
                    if (!first)
                    {
                        builder.AppendInline(" | ");
                    }
                    VisitChildren(cell, builder);
                    first = false;
                }
                builder.NewLine();
                return;
        }

        var isBlock = BlockElements.Contains(name);
        if (isBlock)
        {
            builder.NewLine();
        }
        VisitChildren(element, builder);
        if (isBlock)
        {
            builder.NewLine();
        }
    }

    private static void VisitChildren(INode parent, SectionBuilder builder)
    {
        foreach (var child in parent.ChildNodes)
        {
            Visit(child, builder);
        }
    }

    private static int? HeadingLevel(string name) =>
        name.Length == 2 && name[0] == 'h' && name[1] is >= '1' and <= '6' ? name[1] - '0' : null;

    private static string Collapse(string text) => WhitespaceRegex().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    private sealed class SectionBuilder
    {
        private readonly List<(int Level, string Title)> _headings = [];
        private readonly List<DocumentSection> _sections = [];
        private readonly StringBuilder _text = new();

        public void StartSection(int level, string title)
        {
            Flush();
            _headings.RemoveAll(h => h.Level >= level);
            if (title.Length > 0)
            {
                _headings.Add((level, title));
            }
        }

        public void AppendInline(string text)
        {
            var collapsed = WhitespaceRegex().Replace(text, " ");
            if (collapsed.Length == 0 || (collapsed == " " && (_text.Length == 0 || _text[^1] is ' ' or '\n')))
            {
                return;
            }
            _text.Append(collapsed);
        }

        public void AppendPreformatted(string text)
        {
            NewLine();
            _text.Append(text.Trim('\n', '\r'));
            NewLine();
        }

        public void NewLine()
        {
            if (_text.Length > 0 && _text[^1] != '\n')
            {
                _text.Append('\n');
            }
        }

        public IReadOnlyList<DocumentSection> Complete()
        {
            Flush();
            return _sections;
        }

        private void Flush()
        {
            var lines = _text.ToString()
                .Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && line != "-");
            var text = string.Join('\n', lines);
            if (text.Length > 0)
            {
                _sections.Add(new DocumentSection(_headings.Select(h => h.Title).ToList(), text));
            }
            _text.Clear();
        }
    }
}
