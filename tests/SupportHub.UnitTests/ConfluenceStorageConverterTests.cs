using SupportHub.Infrastructure.Knowledge.Confluence;

namespace SupportHub.UnitTests;

[Trait("Req", "KNW-004")]
public sealed class ConfluenceStorageConverterTests
{
    [Fact]
    public void Splits_by_headings_and_tracks_heading_path()
    {
        const string storage =
            """
            <p>Intro text.</p>
            <h1>Refunds</h1><p>General rules.</p>
            <h2>International</h2><p>Takes <strong>10</strong> days.</p>
            <h1>Delivery</h1><p>Ships daily.</p>
            """;

        var sections = ConfluenceStorageConverter.ToSections(storage);

        Assert.Equal(4, sections.Count);
        Assert.Empty(sections[0].HeadingPath);
        Assert.Equal("Intro text.", sections[0].Text);
        Assert.Equal(["Refunds"], sections[1].HeadingPath);
        Assert.Equal(["Refunds", "International"], sections[2].HeadingPath);
        Assert.Equal("Takes 10 days.", sections[2].Text);
        Assert.Equal(["Delivery"], sections[3].HeadingPath);
    }

    [Fact]
    public void Renders_lists_and_tables_as_lines()
    {
        const string storage =
            """
            <ul><li>First</li><li>Second</li></ul>
            <table><tbody><tr><th>Plan</th><th>Price</th></tr><tr><td>Basic</td><td>10</td></tr></tbody></table>
            """;

        var text = Assert.Single(ConfluenceStorageConverter.ToSections(storage)).Text;

        Assert.Equal("- First\n- Second\nPlan | Price\nBasic | 10", text);
    }

    [Fact]
    public void Keeps_panel_and_code_macro_bodies_and_drops_navigation_macros()
    {
        const string storage =
            """
            <ac:structured-macro ac:name="toc"><ac:parameter ac:name="maxLevel">2</ac:parameter></ac:structured-macro>
            <ac:structured-macro ac:name="info"><ac:rich-text-body><p>Note this.</p></ac:rich-text-body></ac:structured-macro>
            <ac:structured-macro ac:name="code"><ac:parameter ac:name="language">bash</ac:parameter><ac:plain-text-body><![CDATA[curl -X GET /orders[0]]]></ac:plain-text-body></ac:structured-macro>
            """;

        var text = Assert.Single(ConfluenceStorageConverter.ToSections(storage)).Text;

        Assert.Equal("Note this.\ncurl -X GET /orders[0]", text);
    }
}
