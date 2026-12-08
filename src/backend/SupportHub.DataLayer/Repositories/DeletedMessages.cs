namespace SupportHub.DataLayer.Repositories;

/// <summary>What <see cref="IMessageRepository.DeleteByConversationAsync"/> removed.</summary>
public sealed record DeletedMessages(IReadOnlyList<string> MessageIds, IReadOnlyList<string> RawEventIds);
