using Microsoft.Extensions.Logging;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;

namespace SupportHub.Infrastructure.Channels.Simulator;

public sealed class SimulatorOptions
{
    public const string SectionName = "Simulator";

    public bool Enabled { get; set; }
}

/// <summary>Fake messenger: customer messages come from an API call, replies are only logged.</summary>
internal sealed class SimulatorChannelAdapter(TimeProvider clock, ILogger<SimulatorChannelAdapter> logger) : IChannelAdapter
{
    public ChannelType Channel => ChannelType.Simulator;

    public Task<SendResult> SendAsync(OutboundMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Simulator reply to {ChatId}: {Text}", message.ExternalChatId, message.Text);
        return Task.FromResult(new SendResult($"{message.ExternalChatId}:out:{Guid.NewGuid():N}", clock.GetUtcNow().UtcDateTime));
    }
}

public static class SimulatorMessages
{
    public static InboundMessage Create(string customerName, string text, string? chatId, DateTime now)
    {
        var name = string.IsNullOrWhiteSpace(customerName) ? "Test customer" : customerName.Trim();
        var chat = string.IsNullOrWhiteSpace(chatId) ? Slug(name) : chatId.Trim();

        return new InboundMessage(
            Channel: ChannelType.Simulator,
            ExternalChatId: chat,
            ExternalMessageId: $"{chat}:{Guid.NewGuid():N}",
            ChatTitle: name,
            Sender: new InboundSender(chat, name, null),
            Text: text.Trim(),
            Attachments: [],
            SentAt: now);
    }

    private static string Slug(string name) =>
        string.Concat(name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')).Trim('-');
}
