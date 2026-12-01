using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Images;

/// <summary>IMG-021: a draft waits a little for image descriptions that are still being made.</summary>
public static class ImageDraftWait
{
    /// <summary>How far a postponed draft moves ahead.</summary>
    public static readonly TimeSpan PostponeBy = TimeSpan.FromSeconds(3);

    /// <returns>True when a message younger than <paramref name="wait"/> has an image whose description is pending.</returns>
    public static bool ShouldPostpone(IEnumerable<Message> history, DateTime now, TimeSpan wait) =>
        history.Any(m => now - m.CreatedAt < wait && m.Attachments.Any(a => a.DescribeStatus == ImageDescribeStatus.Pending));
}
