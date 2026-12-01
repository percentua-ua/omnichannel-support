using MongoDB.Driver;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Transactions;

internal sealed class MongoUnitOfWork(MongoContext context) : IUnitOfWork
{
    public async Task<T> InTransactionAsync<T>(Func<IDbSession, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        try
        {
            return await context.InTransactionAsync((handle, ct) => work(new MongoDbSession(handle), ct), cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            throw new DuplicateKeyException(ex.Message, ex);
        }
    }
}

internal sealed class MongoDbSession(IClientSessionHandle handle) : IDbSession
{
    public IClientSessionHandle Handle => handle;
}

internal static class DbSessionExtensions
{
    /// <summary>The driver session behind <paramref name="session"/>; null outside a transaction.</summary>
    public static IClientSessionHandle? Handle(this IDbSession? session) => session switch
    {
        null => null,
        MongoDbSession mongo => mongo.Handle,
        _ => throw new ArgumentException($"Unsupported session type {session.GetType().Name}", nameof(session))
    };
}
