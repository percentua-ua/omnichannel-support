using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Knowledge.Markdown;

namespace SupportHub.UnitTests;

[Trait("Req", "KNW-002")]
public sealed class MarkdownSectionParserTests
{
    [Fact]
    public void First_h1_is_title_and_headings_build_the_path()
    {
        const string markdown =
            """
            # Shipping

            Intro.

            ## Prices
            Branch: 80 UAH.

            ### Free shipping
            From 2,000 UAH.

            ## Tracking
            SMS with TTN.
            """;

        var document = MarkdownSectionParser.Parse(markdown);

        Assert.Equal("Shipping", document.Title);
        Assert.Collection(document.Sections,
            s => { Assert.Empty(s.HeadingPath); Assert.Equal("Intro.", s.Text); },
            s => { Assert.Equal(["Prices"], s.HeadingPath); Assert.Equal("Branch: 80 UAH.", s.Text); },
            s => Assert.Equal(["Prices", "Free shipping"], s.HeadingPath),
            s => Assert.Equal(["Tracking"], s.HeadingPath));
    }

    [Fact]
    public void Ignores_hashes_inside_code_fences()
    {
        const string markdown =
            """
            # Doc
            ## Setup
            ```bash
            # not a heading
            echo hi
            ```
            """;

        var section = Assert.Single(MarkdownSectionParser.Parse(markdown).Sections);

        Assert.Equal(["Setup"], section.HeadingPath);
        Assert.Contains("# not a heading", section.Text);
    }

    [Fact]
    public void Document_without_h1_has_no_title() =>
        Assert.Null(MarkdownSectionParser.Parse("Just text.").Title);

    [Fact]
    public void Sample_perfume_shop_knowledge_base_parses_into_titled_chunks()
    {
        var folder = RepositoryPaths.Combine("samples", "perfume-shop", "knowledge");
        var files = Directory.GetFiles(folder, "*.md");
        var chunker = new TextChunker();

        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var document = MarkdownSectionParser.Parse(File.ReadAllText(file));
            var chunks = chunker.Chunk(document.Sections);

            Assert.False(string.IsNullOrWhiteSpace(document.Title), $"{Path.GetFileName(file)} has no # title");
            Assert.NotEmpty(chunks);
            Assert.All(chunks, c => Assert.True(c.Text.Length <= chunker.MaxChars));
        }
    }
}
