using MongoDB.Driver;
using MongoDB.Driver.Core.Configuration;

namespace SupportHub.DataLayer.Mongo;

/// <summary>
/// The one <see cref="MongoClient"/> of the app, with its telemetry (NFR-009, NFR-011): the driver's own OpenTelemetry
/// spans (source <see cref="MongoTelemetry.ActivitySourceName"/>) without <c>db.query.text</c>, so filters and documents
/// with customer data never reach a span, and command and connection-pool events feeding <see cref="MongoMetrics"/>.
/// </summary>
internal static class MongoClientFactory
{
    public static MongoClient Create(string connectionString, MongoMetrics metrics)
    {
        var settings = MongoClientSettings.FromConnectionString(connectionString);
        // 0 = the command text is never added to a span (the driver's default, stated so no one turns it on by accident).
        settings.TracingOptions = new TracingOptions { QueryTextMaxLength = 0 };
        settings.ClusterConfigurator = metrics.Subscribe;
        return new MongoClient(settings);
    }
}
