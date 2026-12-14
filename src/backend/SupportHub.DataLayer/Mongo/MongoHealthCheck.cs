using Microsoft.Extensions.Diagnostics.HealthChecks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace SupportHub.DataLayer.Mongo;

/// <summary>
/// NFR-010: readiness of MongoDB, a <c>ping</c> on the <c>admin</c> database. The timeout is the registration's
/// (<see cref="Timeout"/>); the exception goes to the health check log, never to the HTTP answer.
/// </summary>
internal sealed class MongoHealthCheck(IMongoClient client) : IHealthCheck
{
    public const string Name = "mongodb";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static readonly BsonDocument Ping = new("ping", 1);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await client.GetDatabase("admin").RunCommandAsync<BsonDocument>(Ping, cancellationToken: cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException or OperationCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, "MongoDB did not answer a ping.", ex);
        }
    }
}
