using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Inbox;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Mongo;
using SupportHub.DataLayer.Tenancy;

namespace SupportHub.IntegrationTests;

/// <summary>Two tenants in one app, each with its own fresh database.</summary>
[Collection(MongoCollection.Name)]
public sealed class TenancyTests(MongoFixture mongo)
{
    private static readonly string[] TwoTenants = ["perfume", "bags"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InboundMessage TelegramMessage(string text) => new(
        ChannelType.Telegram, "1001", $"tg:{Guid.NewGuid():N}", "Invented Customer",
        new InboundSender("1001", "Invented Customer", null), text, [], new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc));

    private static Task<long> CountAsync<T>(IMongoCollection<T> collection) =>
        collection.CountDocumentsAsync(FilterDefinition<T>.Empty, cancellationToken: Ct);

    [Fact]
    [Trait("Req", "TEN-030")]
    [Trait("Req", "TEN-031")]
    public async Task A_message_ingested_for_one_tenant_is_only_in_its_database()
    {
        await using var app = await mongo.CreateAppAsync(tenants: TwoTenants);
        string conversationId;
        using (app.Enter("bags"))
        {
            await app.Services.GetRequiredService<InboxIngestService>().IngestAsync(TelegramMessage("Is this bag leather?"), "{}", Ct);
            conversationId = (await app.Mongo.Conversations.Find(_ => true).SingleAsync(Ct)).Id;
            Assert.Equal(1, await CountAsync(app.Mongo.Messages));
        }

        using (app.Enter("perfume"))
        {
            Assert.Equal(0, await CountAsync(app.Mongo.Messages));
            Assert.Equal(0, await CountAsync(app.Mongo.Conversations));
            Assert.Null(await app.Services.GetRequiredService<InboxQueries>().GetConversationAsync(conversationId, Ct));
        }
    }

    [Fact]
    [Trait("Req", "TEN-022")]
    public async Task Database_access_without_a_tenant_throws()
    {
        await using var app = await mongo.CreateAppAsync();
        var context = app.Services.GetRequiredService<MongoContext>();

        // Work started without the test's tenant, like a background loop that forgot to enter one.
        Task<long> task;
        using (ExecutionContext.SuppressFlow())
        {
            task = Task.Run(() => context.Messages.CountDocumentsAsync(FilterDefinition<Message>.Empty, cancellationToken: Ct));
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => task);
        Assert.Contains("No current tenant", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "TEN-032")]
    [Trait("Req", "TEN-033")]
    public async Task Every_tenant_database_gets_the_indexes_and_no_other_database_is_created()
    {
        mongo.SkipWhenUnavailable();
        var before = await DatabaseNamesAsync();
        await using var app = await mongo.CreateAppAsync(tenants: TwoTenants);

        foreach (var tenant in app.Tenants.All)
        {
            using (app.Enter(tenant.Id))
            {
                var indexes = await (await app.Mongo.Messages.Indexes.ListAsync(Ct)).ToListAsync(Ct);
                Assert.Contains(indexes, index => index["name"] == "external_unique");
                var searchIndexes = await (await app.Mongo.KnowledgeChunks.SearchIndexes.ListAsync(cancellationToken: Ct)).ToListAsync(Ct);
                Assert.Equal(["knowledge_text", "knowledge_vector"], searchIndexes.Select(index => index["name"].AsString).Order());
            }
        }
        var created = (await DatabaseNamesAsync()).Except(before).ToList();
        Assert.All(created, name => Assert.Contains(name, app.Tenants.All.Select(t => t.Database).Append(MongoContext.SystemDatabase)));

        async Task<List<string>> DatabaseNamesAsync()
        {
            var client = new MongoClient(mongo.ConnectionString);
            return await (await client.ListDatabaseNamesAsync(Ct)).ToListAsync(Ct);
        }
    }

    [Fact]
    [Trait("Req", "JOB-007")]
    public async Task Another_tenant_neither_lists_nor_retries_a_dead_job()
    {
        await using var app = await mongo.CreateAppAsync(tenants: TwoTenants);
        var queue = app.Services.GetRequiredService<JobQueue>();
        string jobId;
        using (app.Enter("bags"))
        {
            jobId = (await queue.EnqueueAsync("invented_job", new { }, null, Ct)).Id;
            await app.Mongo.Jobs.UpdateOneAsync(j => j.Id == jobId, Builders<Job>.Update.Set(j => j.Status, JobStatus.Dead), cancellationToken: Ct);
        }

        using (app.Enter("perfume"))
        {
            Assert.Empty(await queue.ListAsync(JobStatus.Dead, 50, Ct));
            Assert.False(await queue.RetryDeadAsync(jobId, Ct));
        }
        using (app.Enter("bags"))
        {
            Assert.Equal(JobStatus.Dead, (await queue.ListAsync(JobStatus.Dead, 50, Ct)).Single().Status);
        }
    }

    [Fact]
    [Trait("Req", "TEN-024")]
    [Trait("Req", "TEN-025")]
    public async Task The_catalog_is_seeded_once_and_later_edits_win()
    {
        await using var app = await mongo.CreateAppAsync();
        var catalog = app.Services.GetRequiredService<TenantCatalog>();
        var id = $"shop-{Guid.NewGuid():N}"[..20];
        var tenant = new TenantInfo(id, "Invented Shop", "First description", "unused", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>");

        await catalog.SeedAsync([tenant], Ct);
        await app.Mongo.System.GetCollection<BsonDocument>("tenants").UpdateOneAsync(
            new BsonDocument("_id", id), new BsonDocument("$set", new BsonDocument("name", "Edited Shop")), cancellationToken: Ct);
        await catalog.SeedAsync([tenant with { Name = "Configured Again" }], Ct);

        var document = Assert.Single(await catalog.ListAsync(Ct), d => d.Id == id);
        Assert.Equal("Edited Shop", document.Name);
        Assert.Equal("First description", document.Description);
        Assert.Equal(tenant.IconSvg, await catalog.GetIconAsync(id, Ct));
    }

    [Fact]
    [Trait("Req", "TEN-026")]
    public async Task A_tenant_without_an_icon_file_is_seeded_with_its_monogram()
    {
        await using var app = await mongo.CreateAppAsync();
        var catalog = app.Services.GetRequiredService<TenantCatalog>();
        var id = $"shop-{Guid.NewGuid():N}"[..20];

        await catalog.SeedAsync([new TenantInfo(id, "Invented Shop", "", "unused")], Ct);

        Assert.Equal(TenantCatalog.Monogram(id, "Invented Shop"), await catalog.GetIconAsync(id, Ct));
    }
}
