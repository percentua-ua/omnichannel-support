using System.Diagnostics;
using MongoDB.Driver;
using OpenTelemetry;
using OpenTelemetry.Trace;
using SupportHub.Api.Observability;

namespace SupportHub.ApiTests;

public sealed class MongoRootSpanFilterTests
{
    private sealed class ExportedSpans : BaseProcessor<Activity>
    {
        public List<string> Names { get; } = [];

        public override void OnEnd(Activity data)
        {
            lock (Names)
            {
                Names.Add(data.DisplayName);
            }
        }
    }

    [Fact]
    [Trait("Req", "NFR-009")]
    public void MongoDB_spans_are_kept_under_an_app_span_and_dropped_without_one()
    {
        var id = Guid.NewGuid().ToString("N");
        using var app = new ActivitySource($"SupportHub.Tests.{id}");
        using var mongo = new ActivitySource(MongoTelemetry.ActivitySourceName);
        var exported = new ExportedSpans();
        using var provider = Sdk.CreateTracerProviderBuilder()
            .AddSource(app.Name, mongo.Name)
            .AddProcessor(new MongoRootSpanFilter())
            .AddProcessor(exported)
            .Build();
        var previous = Activity.Current;
        Activity.Current = null;
        try
        {
            using (mongo.StartActivity($"poll operation {id}"))
            using (mongo.StartActivity($"poll command {id}"))
            {
            }
            using (app.StartActivity($"job {id}"))
            using (mongo.StartActivity($"insert operation {id}"))
            using (mongo.StartActivity($"insert command {id}"))
            {
            }
        }
        finally
        {
            Activity.Current = previous;
        }

        Assert.Equal(
            [$"insert command {id}", $"insert operation {id}", $"job {id}"],
            exported.Names.Where(n => n.EndsWith(id, StringComparison.Ordinal)).Order(StringComparer.Ordinal));
    }
}
