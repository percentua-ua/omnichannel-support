using SupportHub.Auth;

namespace SupportHub.Api.Realtime;

/// <summary>
/// AUTH-028: a hub connection is authenticated once, when it opens, so it would keep receiving events after its session
/// ends. This closes the connections whose session is no longer active: right after this instance revokes a session,
/// and every <see cref="CheckInterval"/> for revocations by other instances, expiry and users removed from configuration.
/// </summary>
internal sealed class HubSessionMonitor(
    HubSessionRegistry registry,
    SessionService sessions,
    SessionRevocationSignal revocations,
    ILogger<HubSessionMonitor> logger) : BackgroundService
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var retryDelay = TimeSpan.FromSeconds(2);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await revocations.WaitAsync(CheckInterval, stoppingToken);
                await CloseInactiveAsync(stoppingToken);
                retryDelay = TimeSpan.FromSeconds(2);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Checking the sessions of hub connections failed; retrying in {Delay}", retryDelay);
                await Task.Delay(retryDelay, stoppingToken);
                retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, MaxRetryDelay.Ticks));
            }
        }
    }

    /// <returns>The number of connections closed.</returns>
    internal async Task<int> CloseInactiveAsync(CancellationToken cancellationToken)
    {
        var closed = 0;
        foreach (var session in registry.Snapshot().GroupBy(c => c.SessionId))
        {
            if (await sessions.IsActiveAsync(session.Key, cancellationToken))
            {
                continue;
            }
            foreach (var connection in session)
            {
                connection.Context.Abort();
                registry.Remove(connection.Context.ConnectionId);
                closed++;
            }
            logger.LogInformation("Closed {Count} hub connection(s) of session {SessionId}: the session is no longer active", session.Count(), session.Key);
        }
        return closed;
    }
}
