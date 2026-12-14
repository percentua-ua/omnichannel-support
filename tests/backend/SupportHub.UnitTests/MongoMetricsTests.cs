using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Events;
using MongoDB.Driver.Core.Servers;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.UnitTests;

public sealed class MongoMetricsTests : IDisposable
{
    private sealed record Measurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags);

    // The meter is static, so tests running in parallel record into it too: each test looks only at its own database or pool.
    private readonly string _database = $"supporthub_metrics_{Guid.NewGuid():N}";
    private readonly ConnectionId _connection = new(new ServerId(new ClusterId(), new DnsEndPoint("db.test", 27017)));
    private readonly ConcurrentQueue<Measurement> _measurements = new();
    private readonly MeterListener _listener = new();
    private readonly MongoMetrics _metrics = new();

    public MongoMetricsTests()
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == MongoMetrics.MeterName)
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<double>((i, v, tags, _) => Record(i, v, tags));
        _listener.SetMeasurementEventCallback<long>((i, v, tags, _) => Record(i, v, tags));
        _listener.Start();
    }

    public void Dispose() => _listener.Dispose();

    private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var copy = new Dictionary<string, object?>();
        foreach (var tag in tags)
        {
            copy[tag.Key] = tag.Value;
        }
        _measurements.Enqueue(new Measurement(instrument.Name, value, copy));
    }

    private List<Measurement> Commands() =>
        [.. _measurements.Where(m => m.Instrument == "db.client.operation.duration" && Equals(m.Tags.GetValueOrDefault("db.namespace"), _database))];

    // Only this class raises pool events in the unit tests, so the pool measurements are all its own.
    private List<Measurement> Pool(string instrument) => [.. _measurements.Where(m => m.Instrument == instrument)];

    [Fact]
    [Trait("Req", "NFR-011")]
    public void Each_command_is_measured_by_name_collection_database_and_outcome_without_its_text()
    {
        var db = new DatabaseNamespace(_database);
        var find = new BsonDocument { { "find", "messages" }, { "filter", new BsonDocument("text", "Taras Invented +380000000000") } };
        var insert = new BsonDocument { { "insert", "contacts" }, { "documents", new BsonArray { new BsonDocument("name", "Taras Invented") } } };

        _metrics.OnStarted(new CommandStartedEvent("find", find, db, 1, 101, _connection));
        _metrics.OnSucceeded(new CommandSucceededEvent("find", new BsonDocument("ok", 1), db, 1, 101, _connection, TimeSpan.FromMilliseconds(12)));
        _metrics.OnStarted(new CommandStartedEvent("insert", insert, db, 2, 102, _connection));
        _metrics.OnFailed(new CommandFailedEvent("insert", db, new TimeoutException(), 2, 102, _connection, TimeSpan.FromMilliseconds(30)));

        var measured = Commands();
        Assert.Equal(2, measured.Count);
        var found = Assert.Single(measured, m => Equals(m.Tags["db.operation.name"], "find"));
        Assert.Equal(0.012, found.Value, 6);
        Assert.Equal("mongodb", found.Tags["db.system.name"]);
        Assert.Equal("messages", found.Tags["db.collection.name"]);
        Assert.False(found.Tags.ContainsKey("error.type"));
        Assert.Equal(_database, found.Tags["db.namespace"]);
        var failed = Assert.Single(measured, m => Equals(m.Tags["db.operation.name"], "insert"));
        Assert.Equal("contacts", failed.Tags["db.collection.name"]);
        Assert.Equal(nameof(TimeoutException), failed.Tags["error.type"]);
        Assert.DoesNotContain(measured.SelectMany(m => m.Tags.Values), v => v is string s && s.Contains("Taras", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "NFR-011")]
    public void Collection_comes_from_the_command_name_or_the_collection_field()
    {
        Assert.Equal("drafts", MongoMetrics.CollectionOf(new BsonDocument { { "aggregate", "drafts" }, { "pipeline", new BsonArray() } }));
        Assert.Equal("jobs", MongoMetrics.CollectionOf(new BsonDocument { { "getMore", 42L }, { "collection", "jobs" } }));
        Assert.Null(MongoMetrics.CollectionOf(new BsonDocument("ping", 1)));
        Assert.Null(MongoMetrics.CollectionOf(new BsonDocument()));
    }

    [Fact]
    [Trait("Req", "NFR-011")]
    public void Pooled_connections_in_use_and_the_wait_for_one_are_measured()
    {
        MongoMetrics.OnCheckedOut(new ConnectionPoolCheckedOutConnectionEvent(_connection, TimeSpan.FromMilliseconds(4), 1));
        MongoMetrics.OnCheckedIn(new ConnectionPoolCheckedInConnectionEvent(_connection, TimeSpan.Zero, 1));

        var used = Pool("db.client.connection.count");
        Assert.Equal([1d, -1d], used.Select(m => m.Value));
        Assert.All(used, m => Assert.Equal("used", m.Tags["db.client.connection.state"]));
        var wait = Assert.Single(Pool("db.client.connection.wait_time"));
        Assert.Equal(0.004, wait.Value, 6);
        Assert.Equal("mongodb", wait.Tags["db.system.name"]);
    }
}
