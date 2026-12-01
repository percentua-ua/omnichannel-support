namespace SupportHub.DataLayer.Transactions;

/// <summary>
/// A database transaction handed to repository methods so several writes commit or roll back together.
/// Opaque on purpose: only repositories know what is behind it.
/// </summary>
public interface IDbSession;
