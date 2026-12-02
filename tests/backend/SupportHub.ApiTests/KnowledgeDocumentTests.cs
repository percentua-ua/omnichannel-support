using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace SupportHub.ApiTests;

[Trait("Req", "KNW-006")]
public sealed class KnowledgeDocumentTests
{
    private static readonly Uri Documents = new("/api/t/perfume/knowledge/documents", UriKind.Relative);

    [Fact]
    public async Task Upload_of_a_non_markdown_file_is_rejected()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes("hello"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "files", "notes.txt");

        using var response = await client.PostAsync(Documents, form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("only .md files", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
