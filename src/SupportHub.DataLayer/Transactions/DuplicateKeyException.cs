namespace SupportHub.DataLayer.Transactions;

/// <summary>A write broke a unique index, e.g. the same channel message delivered twice concurrently.</summary>
public sealed class DuplicateKeyException(string message, Exception? innerException = null) : Exception(message, innerException);
