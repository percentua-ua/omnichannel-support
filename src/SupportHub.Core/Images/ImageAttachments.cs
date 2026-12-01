using SupportHub.Common.Enums;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Images;

/// <summary>Which attachments are images, and which of them get described (IMG-002, IMG-003).</summary>
public static class ImageAttachments
{
    private static readonly HashSet<string> ImageTypes = ["photo", "image", "picture"];

    private static readonly HashSet<string> ImageMimeTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];

    /// <summary>IMG-002: photos and pictures from every channel, and image documents; never stickers.</summary>
    public static bool IsImage(Attachment attachment) =>
        ImageTypes.Contains(attachment.Type)
        || (attachment.Type == "document" && attachment.MimeType is { } mime && ImageMimeTypes.Contains(mime.ToLowerInvariant()));

    /// <summary>
    /// Marks the first <paramref name="maxPerMessage"/> images <see cref="ImageDescribeStatus.Pending"/> and later ones
    /// <see cref="ImageDescribeStatus.Skipped"/>; other attachments are returned unchanged.
    /// </summary>
    /// <returns>The attachments, and the indexes of the ones to describe.</returns>
    public static (List<Attachment> Attachments, List<int> ToDescribe) MarkForDescription(IReadOnlyList<Attachment> attachments, int maxPerMessage)
    {
        var marked = new List<Attachment>(attachments.Count);
        var toDescribe = new List<int>();
        for (var i = 0; i < attachments.Count; i++)
        {
            var attachment = attachments[i];
            if (!IsImage(attachment))
            {
                marked.Add(attachment);
            }
            else if (toDescribe.Count < maxPerMessage)
            {
                toDescribe.Add(i);
                marked.Add(attachment with { DescribeStatus = ImageDescribeStatus.Pending });
            }
            else
            {
                marked.Add(attachment with { DescribeStatus = ImageDescribeStatus.Skipped, DescribeError = $"Only {maxPerMessage} images per message are described" });
            }
        }
        return (marked, toDescribe);
    }
}
