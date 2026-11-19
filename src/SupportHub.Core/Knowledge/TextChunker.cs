using System.Text;

namespace SupportHub.Core.Knowledge;

public sealed record TextChunk(IReadOnlyList<string> HeadingPath, string Text);

/// <summary>
/// Packs document sections into chunks of at most <see cref="MaxChars"/> characters.
/// Small consecutive sections are merged; large sections are split on paragraph, then sentence, then word boundaries.
/// </summary>
public sealed class TextChunker(int maxChars = 2400, int overlapChars = 300)
{
    public int MaxChars { get; } = maxChars > 0 ? maxChars : throw new ArgumentOutOfRangeException(nameof(maxChars));
    public int OverlapChars { get; } = overlapChars >= 0 && overlapChars < maxChars
        ? overlapChars
        : throw new ArgumentOutOfRangeException(nameof(overlapChars));

    public IReadOnlyList<TextChunk> Chunk(IEnumerable<DocumentSection> sections)
    {
        var chunks = new List<TextChunk>();
        var buffer = new StringBuilder();
        IReadOnlyList<string> bufferPath = [];

        void Flush()
        {
            var text = buffer.ToString().Trim();
            if (text.Length > 0)
            {
                chunks.Add(new TextChunk(bufferPath, text));
            }
            buffer.Clear();
        }

        foreach (var section in sections)
        {
            var body = section.Text.Trim();
            if (body.Length == 0)
            {
                continue;
            }
            var heading = section.HeadingPath.Count > 0 ? section.HeadingPath[^1] : null;
            var block = heading is null ? body : $"{heading}\n{body}";

            if (buffer.Length > 0 && buffer.Length + block.Length + 2 <= MaxChars)
            {
                buffer.Append("\n\n").Append(block);
                continue;
            }

            Flush();
            bufferPath = section.HeadingPath;

            if (block.Length <= MaxChars)
            {
                buffer.Append(block);
                continue;
            }

            var pieces = SplitOversized(block);
            for (var i = 0; i < pieces.Count - 1; i++)
            {
                chunks.Add(new TextChunk(section.HeadingPath, pieces[i]));
            }
            buffer.Append(pieces[^1]);
        }

        Flush();
        return chunks;
    }

    private List<string> SplitOversized(string block)
    {
        var units = SplitIntoUnits(block);
        var pieces = new List<string>();
        var current = new StringBuilder();

        foreach (var unit in units)
        {
            if (current.Length > 0 && current.Length + unit.Length + 1 > MaxChars)
            {
                var piece = current.ToString().Trim();
                pieces.Add(piece);
                current.Clear();
                var overlap = TailOverlap(piece);
                if (overlap.Length > 0 && overlap.Length + unit.Length + 1 <= MaxChars)
                {
                    current.Append(overlap).Append(' ');
                }
            }
            current.Append(unit).Append(' ');
        }

        if (current.Length > 0)
        {
            pieces.Add(current.ToString().Trim());
        }
        return pieces;
    }

    /// <summary>Paragraphs → sentences → words, so that every unit fits into <see cref="MaxChars"/>.</summary>
    private List<string> SplitIntoUnits(string text)
    {
        var units = new List<string>();
        foreach (var paragraph in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (paragraph.Length <= MaxChars)
            {
                units.Add(paragraph);
                continue;
            }

            foreach (var sentence in SplitSentences(paragraph))
            {
                if (sentence.Length <= MaxChars)
                {
                    units.Add(sentence);
                    continue;
                }

                foreach (var word in sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    for (var start = 0; start < word.Length; start += MaxChars)
                    {
                        units.Add(word.Substring(start, Math.Min(MaxChars, word.Length - start)));
                    }
                }
            }
        }
        return units;
    }

    private static IEnumerable<string> SplitSentences(string paragraph)
    {
        var start = 0;
        for (var i = 0; i < paragraph.Length - 1; i++)
        {
            if (paragraph[i] is '.' or '!' or '?' && paragraph[i + 1] == ' ')
            {
                yield return paragraph[start..(i + 1)];
                start = i + 2;
            }
        }
        if (start < paragraph.Length)
        {
            yield return paragraph[start..];
        }
    }

    private string TailOverlap(string piece)
    {
        if (OverlapChars == 0 || piece.Length <= OverlapChars)
        {
            return "";
        }
        var tail = piece[^OverlapChars..];
        var firstSpace = tail.IndexOf(' ');
        return firstSpace >= 0 ? tail[(firstSpace + 1)..] : tail;
    }
}
