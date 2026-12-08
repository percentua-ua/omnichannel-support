using System.Threading.Channels;

namespace SupportHub.Auth;

/// <summary>
/// Raised whenever this instance revokes a session, so long-lived connections (the SignalR hub) are checked at once
/// instead of at the next periodic check (AUTH-028). Several revocations before the check collapse into one.
/// </summary>
public sealed class SessionRevocationSignal
{
    private readonly Channel<bool> _revocations = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Notify() => _revocations.Writer.TryWrite(true);

    /// <summary>Waits until <see cref="Notify"/> is called or <paramref name="timeout"/> passes.</summary>
    /// <returns>True when a revocation was signalled.</returns>
    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        try
        {
            await _revocations.Reader.ReadAsync(timer.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
