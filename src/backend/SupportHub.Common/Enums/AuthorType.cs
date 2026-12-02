namespace SupportHub.Common.Enums;

public enum AuthorType
{
    Customer,

    /// <summary>The person who reviews drafts and replies to customers: a reply they wrote or a draft they edited.</summary>
    Operator,

    /// <summary>An AI draft sent unchanged after an operator approved it.</summary>
    Ai
}
