namespace SupportHub.Common.Enums;

/// <summary>Who the conversation is waiting for. The operator is the person who reviews drafts and replies to customers.</summary>
public enum ConversationStatus
{
    WaitingOperator,
    WaitingCustomer,
    Closed
}
