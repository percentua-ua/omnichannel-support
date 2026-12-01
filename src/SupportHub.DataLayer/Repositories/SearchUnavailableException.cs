namespace SupportHub.DataLayer.Repositories;

/// <summary>Vector or full-text search can't run, e.g. MongoDB without mongot or a missing search index.</summary>
public sealed class SearchUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);
