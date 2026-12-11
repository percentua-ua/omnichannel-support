namespace SupportHub.Evals.Running;

/// <summary>Stops starting calls once the cost so far plus the expected cost of the calls in flight reaches the limit.</summary>
/// <param name="unknownCallUsd">Expected cost of a call in flight before any billed call has finished.</param>
internal sealed class Budget(double limitUsd, double unknownCallUsd)
{
    private readonly Lock _lock = new();
    private double _spentUsd;
    private int _billed;
    private int _inFlight;

    public bool Reached { get; private set; }

    public bool TryStart()
    {
        lock (_lock)
        {
            var meanUsd = _billed == 0 ? unknownCallUsd : _spentUsd / _billed;
            if (Reached || _spentUsd + (_inFlight * meanUsd) >= limitUsd)
            {
                Reached = true;
                return false;
            }
            _inFlight++;
            return true;
        }
    }

    /// <param name="billed">False for a call that was not billed (HTTP error): it doesn't lower the expected cost of the others.</param>
    public void Finish(double costUsd, bool billed)
    {
        lock (_lock)
        {
            _inFlight--;
            _billed += billed ? 1 : 0;
            _spentUsd += costUsd;
        }
    }
}
