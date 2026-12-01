namespace SupportHub.Common.Enums;

public enum ReplyWindowState
{
    /// <summary>Free-form replies are allowed.</summary>
    Open,

    /// <summary>WhatsApp after 24 hours: only approved templates can be sent.</summary>
    TemplateOnly,

    /// <summary>Instagram between 24 hours and 7 days: free-form replies need the <c>HUMAN_AGENT</c> tag.</summary>
    HumanAgent,

    /// <summary>Nothing can be sent until the customer writes again.</summary>
    Closed
}
