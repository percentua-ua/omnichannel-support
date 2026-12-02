using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Core.Knowledge;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class KnowledgeDocumentTests(MongoFixture mongo)
{
    private static KnowledgeUpload File(string name, string content) => new(name, Encoding.UTF8.GetBytes(content));

    [Fact]
    [Trait("Req", "KNW-005")]
    [Trait("Req", "KNW-006")]
    public async Task Uploading_the_same_file_name_replaces_the_document_and_delete_removes_it()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        var service = app.Services.GetRequiredService<KnowledgeDocumentService>();

        var first = await service.UploadAsync([File("shipping.md", "# Shipping\n\nWe ship in 2 days.")], ct);
        var second = await service.UploadAsync([File("shipping.md", "# Delivery\n\nWe ship in 1 day.")], ct);

        Assert.Null(second.Error);
        Assert.Equal(first.Documents[0].Id, second.Documents[0].Id);
        var stored = Assert.Single(await service.ListAsync(ct));
        Assert.Equal("Delivery", stored.Title);
        Assert.Equal("", stored.Content);
        Assert.Equal("# Delivery\n\nWe ship in 1 day.", (await service.GetAsync(stored.Id, ct))!.Content);

        var source = app.Services.GetServices<IKnowledgeSource>().Single(s => s.Name == "uploads");
        var listed = await source.ListAsync(ct).SingleAsync(ct);
        Assert.Equal(stored.Id, listed.Id);
        Assert.Equal($"/api/t/{MongoFixture.Tenant}/knowledge/documents/{stored.Id}/content", listed.Url);

        Assert.True(await service.DeleteAsync(stored.Id, ct));
        Assert.Empty(await service.ListAsync(ct));
        Assert.False(await service.DeleteAsync(stored.Id, ct));
    }
}
