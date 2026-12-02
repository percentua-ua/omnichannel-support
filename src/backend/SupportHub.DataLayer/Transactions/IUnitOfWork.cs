namespace SupportHub.DataLayer.Transactions;

public interface IUnitOfWork
{
    /// <summary>
    /// Runs <paramref name="work"/> in one transaction; transient errors are retried, so <paramref name="work"/> may run more than once.
    /// </summary>
    /// <exception cref="DuplicateKeyException">A write broke a unique index; nothing was committed.</exception>
    Task<T> InTransactionAsync<T>(Func<IDbSession, CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
