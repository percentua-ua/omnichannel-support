using System.Globalization;
using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.DataLayer.Entities;
using Telegram.Bot.Types;
using TgMessage = Telegram.Bot.Types.Message;

namespace SupportHub.Integrations.Telegram;

internal static class TelegramUpdateMapper
{
    /// <summary>Maps a new customer message. Edits, service messages and messages from bots are ignored.</summary>
    public static InboundMessage? Map(Update update)
    {
        var message = update.Message;
        if (message?.From is not { IsBot: false } from)
        {
            return null;
        }

        var text = message.Text ?? message.Caption ?? "";
        var attachments = MapAttachments(message);
        if (text.Length == 0 && attachments.Count == 0)
        {
            return null;
        }

        var chatId = message.Chat.Id.ToString(CultureInfo.InvariantCulture);
        var senderName = string.Join(' ', new[] { from.FirstName, from.LastName }.Where(n => !string.IsNullOrWhiteSpace(n)));

        return new InboundMessage(
            Channel: ChannelType.Telegram,
            ExternalChatId: chatId,
            // Telegram message ids are only unique within a chat.
            ExternalMessageId: $"{chatId}:{message.Id}",
            ChatTitle: message.Chat.Title ?? senderName,
            Sender: new InboundSender(from.Id.ToString(CultureInfo.InvariantCulture), senderName, from.Username),
            Text: text,
            Attachments: attachments,
            SentAt: DateTime.SpecifyKind(message.Date, DateTimeKind.Utc));
    }

    private static List<Attachment> MapAttachments(TgMessage message)
    {
        var attachments = new List<Attachment>();
        if (message.Photo is { Length: > 0 } photos)
        {
            attachments.Add(new Attachment("photo", photos.MaxBy(p => p.Width * p.Height)!.FileId, "image/jpeg", null));
        }
        if (message.Document is { } document)
        {
            attachments.Add(new Attachment("document", document.FileId, document.MimeType, document.FileName));
        }
        if (message.Voice is { } voice)
        {
            attachments.Add(new Attachment("voice", voice.FileId, voice.MimeType, null));
        }
        if (message.Audio is { } audio)
        {
            attachments.Add(new Attachment("audio", audio.FileId, audio.MimeType, audio.FileName));
        }
        if (message.Video is { } video)
        {
            attachments.Add(new Attachment("video", video.FileId, video.MimeType, video.FileName));
        }
        if (message.Sticker is { } sticker)
        {
            attachments.Add(new Attachment("sticker", sticker.FileId, null, null));
        }
        return attachments;
    }
}
