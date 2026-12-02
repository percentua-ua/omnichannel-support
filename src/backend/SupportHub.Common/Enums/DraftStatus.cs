namespace SupportHub.Common.Enums;

public enum DraftStatus
{
    Pending,
    Approved,
    Edited,
    Rejected,
    /// <summary>No longer offered: a newer draft or an operator reply made it out of date (formerly <c>Superseded</c>).</summary>
    Obsolete
}
