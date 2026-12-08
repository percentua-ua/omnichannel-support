using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.DataLayer.Repositories;

public interface IDraftRepository
{
    Task<Draft?> GetAsync(string id, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(string id, CancellationToken cancellationToken);

    /// <summary>The newest pending draft of the conversation.</summary>
    Task<Draft?> GetPendingAsync(string conversationId, CancellationToken cancellationToken);

    /// <summary>Sets <see cref="Draft.Id"/> on <paramref name="draft"/>.</summary>
    Task InsertAsync(Draft draft, IDbSession session, CancellationToken cancellationToken);

    /// <summary>Marks every pending draft of the conversation as obsolete.</summary>
    Task MarkPendingObsoleteAsync(string conversationId, IDbSession session, CancellationToken cancellationToken);

    /// <summary>Approves (<see cref="DraftStatus.Approved"/> or <see cref="DraftStatus.Edited"/>) a draft that is still pending.</summary>
    /// <returns>False when the draft is no longer pending.</returns>
    Task<bool> TryApproveAsync(
        string id, DraftStatus status, string finalText, DateTime reviewedAt, IDbSession session, CancellationToken cancellationToken);

    Task DeleteByConversationAsync(string conversationId, IDbSession session, CancellationToken cancellationToken);

    /// <returns>False when the draft is missing or no longer pending.</returns>
    Task<bool> TryRejectAsync(string id, string? reason, DateTime reviewedAt, CancellationToken cancellationToken);
}
