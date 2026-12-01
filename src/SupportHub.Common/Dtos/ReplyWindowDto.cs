using SupportHub.Common.Enums;

namespace SupportHub.Common.Dtos;

/// <summary>CHN-061</summary>
/// <param name="EndsAt">When the current state ends; null when it never does.</param>
public sealed record ReplyWindowDto(ReplyWindowState State, DateTime? EndsAt);
