using System.Globalization;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Core.Text;
using Telegram.Bot;
using TgMessage = Telegram.Bot.Types.Message;

namespace SupportHub.Infrastructure.Channels.Telegram;

internal sealed class TelegramChannelAdapter(ITelegramBotClient bot) : IChannelAdapter
{
    /// <summary>Telegram rejects message texts longer than 4096 characters.</summary>
    internal const int MaxMessageLength = 4096;

    public ChannelType Channel => ChannelType.Telegram;

    public async Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        var chatId = long.Parse(message.ExternalChatId, CultureInfo.InvariantCulture);
        TgMessage? last = null;
        foreach (var part in SplitForTelegram(message.Text))
        {
            last = await bot.SendMessage(chatId, part, cancellationToken: cancellationToken);
        }

        return new SendResult($"{message.ExternalChatId}:{last!.Id}", DateTime.SpecifyKind(last.Date, DateTimeKind.Utc));
    }

    /// <summary>Splits on line breaks where possible so long answers stay readable.</summary>
    internal static IEnumerable<string> SplitForTelegram(string text) => MessageSplitter.Split(text, MaxMessageLength);
}
