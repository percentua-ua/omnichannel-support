namespace SupportHub.Common.Enums;

public enum ReplyOutcome
{
    Queued,
    NotFound,
    NotPending,
    EmptyText,

    /// <summary>The reply window only allows templates or nothing (CHN-062).</summary>
    WindowClosed,

    /// <summary>The template request is invalid; the reply result carries the reason (CHN-066).</summary>
    InvalidTemplate
}
