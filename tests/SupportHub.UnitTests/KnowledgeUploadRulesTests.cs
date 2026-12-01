using System.Text;
using SupportHub.Core.Knowledge;

namespace SupportHub.UnitTests;

[Trait("Req", "KNW-006")]
public sealed class KnowledgeUploadRulesTests
{
    private static KnowledgeUpload File(string name, string content = "# Shipping\n\nWe ship in 2 days.") =>
        new(name, Encoding.UTF8.GetBytes(content));

    [Fact]
    public void Accepts_markdown_files()
    {
        Assert.Null(KnowledgeUploadRules.Validate([File("shipping.md"), File("Returns.MD")]));
    }

    [Theory]
    [InlineData("notes.txt", "not a Markdown file")]
    [InlineData("shipping.md.exe", "not a Markdown file")]
    public void Rejects_other_file_types(string name, string error)
    {
        Assert.Contains(error, KnowledgeUploadRules.Validate([File(name)]));
    }

    [Fact]
    public void Rejects_the_same_name_twice_in_one_upload()
    {
        Assert.Contains("uploaded twice", KnowledgeUploadRules.Validate([File("faq.md"), File("faq.md")]));
    }

    [Fact]
    public void Rejects_empty_and_oversized_files()
    {
        Assert.Contains("is empty", KnowledgeUploadRules.Validate([File("empty.md", "  \n")]));
        Assert.Contains("larger than", KnowledgeUploadRules.Validate([new KnowledgeUpload("big.md", new byte[KnowledgeUploadRules.MaxFileBytes + 1])]));
    }

    [Fact]
    public void Rejects_text_that_is_not_utf8()
    {
        Assert.Contains("not UTF-8", KnowledgeUploadRules.Validate([new KnowledgeUpload("latin.md", [0x23, 0x20, 0xE9, 0x74, 0xE9])]));
    }

    [Fact]
    public void Keeps_only_the_file_name_and_drops_the_byte_order_mark()
    {
        Assert.Equal("faq.md", KnowledgeUploadRules.NormalizeFileName(@"C:\docs\faq.md"));
        Assert.Equal("# Hi", KnowledgeUploadRules.Decode([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("# Hi")]));
    }
}
