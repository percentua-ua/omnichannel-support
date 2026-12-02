using System.Globalization;
using Microsoft.Extensions.Options;
using SupportHub.Common.Enums;
using SupportHub.Common.Helpers;
using SupportHub.Core.Integrations;
using Telegram.Bot;
using TgMessage = Telegram.Bot.Types.Message;

namespace SupportHub.Integrations.Telegram;

/// <param name="bot">The current tenant's bot client.</param>
internal sealed class TelegramChannelAdapter(Func<ITelegramBotClient> bot, IOptions<TelegramOptions> options) : IChannelAdapter
{
    /// <summary>Telegram rejects message texts longer than 4096 characters.</summary>
    internal const int MaxMessageLength = 4096;

    public ChannelType Channel => ChannelType.Telegram;

    public bool IsEnabled => options.Value.IsEnabled;

    public async Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        var chatId = long.Parse(message.ExternalChatId, CultureInfo.InvariantCulture);
        var client = bot();
        TgMessage? last = null;
        foreach (var part in SplitForTelegram(message.Text))
        {
            last = await client.SendMessage(chatId, part, cancellationToken: cancellationToken);
        }

        return new SendResult($"{message.ExternalChatId}:{last!.Id}", DateTime.SpecifyKind(last.Date, DateTimeKind.Utc));
    }

    /// <summary>Splits on line breaks where possible so long answers stay readable.</summary>
    internal static IEnumerable<string> SplitForTelegram(string text) => MessageSplitter.Split(text, MaxMessageLength);
}
