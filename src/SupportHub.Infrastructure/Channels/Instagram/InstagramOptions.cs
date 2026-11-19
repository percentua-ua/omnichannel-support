namespace SupportHub.Infrastructure.Channels.Instagram;

public sealed class InstagramOptions
{
    public const string SectionName = "Instagram";

    /// <summary>Long-lived Instagram user token with <c>instagram_business_manage_messages</c>.</summary>
    public string AccessToken { get; set; } = "";

    /// <summary>Instagram professional account id (the webhook's <c>entry.id</c>).</summary>
    public string AccountId { get; set; } = "";

    public bool IsEnabled => !string.IsNullOrWhiteSpace(AccessToken) && !string.IsNullOrWhiteSpace(AccountId);
}
