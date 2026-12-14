using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using MongoDB.Bson;
using MongoDB.Driver.Core.Configuration;
using MongoDB.Driver.Core.Events;

namespace SupportHub.DataLayer.Mongo;

/// <summary>
/// NFR-011: MongoDB load as OpenTelemetry database client metrics (meter <see cref="MeterName"/>), from the driver's
/// events (the driver has no metrics of its own):
/// <list type="bullet">
/// <item><c>db.client.operation.duration</c> (s): one measurement per command, by command, collection, database and
/// <c>error.type</c>. Its count is the command rate.</item>
/// <item><c>db.client.connection.count</c> (state <c>used</c>): pooled connections checked out right now.</item>
/// <item><c>db.client.connection.wait_time</c> (s): how long a command waited for a pooled connection.</item>
/// </list>
/// Only names are taken from a command, never its filter or documents.
/// </summary>
public sealed class MongoMetrics
{
    public const string MeterName = "SupportHub.MongoDB";

    private static readonly KeyValuePair<string, object?> MongoDb = new("db.system.name", "mongodb");

    // OpenTelemetry's advice for database durations: most commands take milliseconds, a slow one seconds.
    private static readonly InstrumentAdvice<double> Seconds = new() { HistogramBucketBoundaries = [0.001, 0.005, 0.01, 0.05, 0.1, 0.5, 1, 5, 10] };

    private static readonly Meter Meter = new(MeterName);
    private static readonly Histogram<double> Duration = Meter.CreateHistogram("db.client.operation.duration", "s", "Duration of MongoDB commands.", advice: Seconds);
    private static readonly UpDownCounter<long> Connections = Meter.CreateUpDownCounter<long>("db.client.connection.count", "{connection}", "MongoDB pooled connections in use.");
    private static readonly Histogram<double> Wait = Meter.CreateHistogram("db.client.connection.wait_time", "s", "Wait for a pooled MongoDB connection.", advice: Seconds);

    private static readonly TagList Used = new() { MongoDb, { "db.client.connection.state", "used" } };

    // The end events have no command, so the collection is kept from the start event, by request id (unique per process).
    private readonly ConcurrentDictionary<int, string?> _collections = new();

    /// <summary>Hooks the handlers into a client's cluster (<c>MongoClientSettings.ClusterConfigurator</c>).</summary>
    public void Subscribe(ClusterBuilder cluster) => cluster
        .Subscribe<CommandStartedEvent>(OnStarted)
        .Subscribe<CommandSucceededEvent>(OnSucceeded)
        .Subscribe<CommandFailedEvent>(OnFailed)
        .Subscribe<ConnectionPoolCheckedOutConnectionEvent>(OnCheckedOut)
        .Subscribe<ConnectionPoolCheckedInConnectionEvent>(OnCheckedIn);

    internal void OnStarted(CommandStartedEvent e)
    {
        if (Duration.Enabled)
        {
            _collections[e.RequestId] = CollectionOf(e.Command);
        }
    }

    internal void OnSucceeded(CommandSucceededEvent e) =>
        OnEnded(e.RequestId, e.CommandName, e.DatabaseNamespace?.DatabaseName, e.Duration, errorType: null);

    internal void OnFailed(CommandFailedEvent e) =>
        OnEnded(e.RequestId, e.CommandName, e.DatabaseNamespace?.DatabaseName, e.Duration, e.Failure?.GetType().Name);

    private void OnEnded(int requestId, string command, string? database, TimeSpan duration, string? errorType)
    {
        _collections.TryRemove(requestId, out var collection);
        var tags = new TagList { MongoDb, { "db.operation.name", command }, { "db.namespace", database }, { "db.collection.name", collection } };
        if (errorType is not null)
        {
            tags.Add("error.type", errorType);
        }
        Duration.Record(duration.TotalSeconds, tags);
    }

    internal static void OnCheckedOut(ConnectionPoolCheckedOutConnectionEvent e)
    {
        Connections.Add(1, Used);
        Wait.Record(e.Duration.TotalSeconds, MongoDb);
    }

    internal static void OnCheckedIn(ConnectionPoolCheckedInConnectionEvent e) => Connections.Add(-1, Used);

    /// <summary>
    /// The collection of <c>{ find: "messages", … }</c>-style commands, or the <c>collection</c> field of <c>getMore</c>;
    /// null for database-level commands (<c>ping</c>, <c>aggregate: 1</c>, <c>listCollections</c>).
    /// </summary>
    internal static string? CollectionOf(BsonDocument? command) => command switch
    {
        { ElementCount: > 0 } when command[0] is BsonString name => name.Value,
        not null when command.TryGetValue("collection", out var name) && name is BsonString s => s.Value,
        _ => null,
    };
}
