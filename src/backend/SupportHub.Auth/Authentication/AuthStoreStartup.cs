using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Auth;

/// <summary>Creates the session store's indexes (TTL on expiry); a failure is logged, sign-in then fails per request.</summary>
internal sealed class AuthStoreStartup(IAuthSessionRepository repository, ILogger<AuthStoreStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await repository.CreateIndexesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not create the indexes of the auth session store");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
