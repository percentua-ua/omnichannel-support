using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace SupportHub.IntegrationTests;

[Collection(MongoCollection.Name)]
public sealed class MongoTracingTests(MongoFixture mongo)
{
    [Fact]
    [Trait("Req", "NFR-009")]
    public async Task Commands_are_child_spans_with_names_but_never_their_text()
    {
        await using var app = await mongo.CreateAppAsync();
        var ct = TestContext.Current.CancellationToken;
        const string customerText = "Invented Customer +380001112233";
        using var appSource = new ActivitySource($"SupportHub.Tests.{Guid.NewGuid():N}");
        var spans = new ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == appSource.Name || source.Name == MongoTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);
        var collection = app.Services.GetRequiredService<IMongoClient>()
            .GetDatabase(app.Tenants.All[0].Database)
            .GetCollection<BsonDocument>("tracing_probe");

        ActivityTraceId traceId;
        using (var parent = appSource.StartActivity("job test"))
        {
            traceId = parent!.TraceId;
            await collection.InsertOneAsync(new BsonDocument("text", customerText), cancellationToken: ct);
            await collection.Find(new BsonDocument("text", customerText)).FirstOrDefaultAsync(ct);
        }

        var mongoSpans = spans.Where(s => s.TraceId == traceId && s.Source.Name == MongoTelemetry.ActivitySourceName).ToList();
        Assert.Contains(mongoSpans, s => Equals(s.GetTagItem("db.operation.name"), "insert") && Equals(s.GetTagItem("db.collection.name"), "tracing_probe"));
        Assert.Contains(mongoSpans, s => Equals(s.GetTagItem("db.operation.name"), "find") && Equals(s.GetTagItem("db.collection.name"), "tracing_probe"));
        Assert.All(mongoSpans, s => Assert.Null(s.GetTagItem("db.query.text")));
        Assert.DoesNotContain(mongoSpans.SelectMany(s => s.TagObjects), t => t.Value?.ToString()?.Contains("Invented", StringComparison.Ordinal) == true);
    }
}
