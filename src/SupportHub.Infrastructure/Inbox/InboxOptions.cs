namespace SupportHub.Infrastructure.Inbox;

public sealed class InboxOptions
{
    public const string SectionName = "Inbox";

    /// <summary>Quiet period after the last customer message before a draft is generated.</summary>
    public TimeSpan DraftDebounce { get; set; } = TimeSpan.FromSeconds(5);
}
