namespace SupportHub.Core.Domain;

public enum ChannelType
{
    Telegram,
    WhatsApp,
    Instagram,
    Viber,

    /// <summary>Development-only channel for trying the flow without a messenger account.</summary>
    Simulator
}

public enum ConversationStatus
{
    WaitingAgent,
    WaitingCustomer,
    Closed
}

public enum MessageDirection
{
    Inbound,
    Outbound
}

public enum AuthorType
{
    Customer,
    Agent,
    Ai
}

public enum DeliveryStatus
{
    Pending,
    Sent,
    Failed
}

public enum DraftStatus
{
    Pending,
    Approved,
    Edited,
    Rejected,
    Superseded
}

public enum JobStatus
{
    Pending,
    Running,
    Done,
    Dead
}
