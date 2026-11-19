using SupportHub.Core.Knowledge;

namespace SupportHub.UnitTests;

[Trait("Req", "KNW-013")]
public sealed class TextChunkerTests
{
    [Fact]
    public void Merges_small_sections_into_one_chunk()
    {
        var chunker = new TextChunker(maxChars: 200, overlapChars: 20);

        var chunks = chunker.Chunk(
        [
            new DocumentSection(["Refunds"], "Refunds take 5 days."),
            new DocumentSection(["Refunds", "Abroad"], "International refunds take 10 days.")
        ]);

        var chunk = Assert.Single(chunks);
        Assert.Equal(["Refunds"], chunk.HeadingPath);
        Assert.Contains("Refunds take 5 days.", chunk.Text);
        Assert.Contains("Abroad\nInternational refunds take 10 days.", chunk.Text);
    }

    [Fact]
    public void Starts_new_chunk_when_section_does_not_fit()
    {
        var chunker = new TextChunker(maxChars: 60, overlapChars: 10);

        var chunks = chunker.Chunk(
        [
            new DocumentSection(["A"], new string('a', 40)),
            new DocumentSection(["B"], new string('b', 40))
        ]);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(["A"], chunks[0].HeadingPath);
        Assert.Equal(["B"], chunks[1].HeadingPath);
    }

    [Fact]
    public void Splits_oversized_section_and_respects_max_length()
    {
        var chunker = new TextChunker(maxChars: 100, overlapChars: 20);
        var sentences = string.Join(' ', Enumerable.Range(1, 30).Select(i => $"Sentence number {i} is here."));

        var chunks = chunker.Chunk([new DocumentSection(["Long"], sentences)]);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 100, $"Chunk length {c.Text.Length}"));
        Assert.All(chunks, c => Assert.Equal(["Long"], c.HeadingPath));
        Assert.Contains("Sentence number 30 is here.", chunks[^1].Text);
    }

    [Fact]
    public void Overlaps_consecutive_pieces_of_a_split_section()
    {
        var chunker = new TextChunker(maxChars: 80, overlapChars: 30);
        var words = string.Join(' ', Enumerable.Range(1, 60).Select(i => $"w{i}"));

        var chunks = chunker.Chunk([new DocumentSection([], words)]);

        Assert.True(chunks.Count > 1);
        var lastWordOfFirst = chunks[0].Text.Split(' ')[^1];
        Assert.Contains(lastWordOfFirst, chunks[1].Text);
    }

    [Fact]
    public void Skips_empty_sections()
    {
        var chunks = new TextChunker().Chunk([new DocumentSection(["Empty"], "   ")]);

        Assert.Empty(chunks);
    }
}
