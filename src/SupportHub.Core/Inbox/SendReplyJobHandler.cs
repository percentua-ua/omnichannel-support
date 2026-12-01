using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Enums;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.Core.Inbox;

internal sealed class SendReplyJobHandler(
    IMessageRepository messages,
    IConversationRepository conversations,
    IEnumerable<IChannelAdapter> adapters,
    TimeProvider clock,
    ILogger<SendReplyJobHandler> logger) : IJobHandler
{
    internal const string WindowClosedError = "The messaging window closed before the message was sent.";

    private readonly Dictionary<ChannelType, IChannelAdapter> _adapters = adapters.ToDictionary(a => a.Channel);

    public string JobType => JobTypes.SendReply;

    public TimeSpan Timeout => TimeSpan.FromSeconds(60);

    public async Task HandleAsync(Job job, CancellationToken cancellationToken)
    {
        var payload = JobQueue.ReadPayload<SendReplyPayload>(job);
        var message = await messages.GetAsync(payload.MessageId, cancellationToken)
                      ?? throw new InvalidOperationException($"Message {payload.MessageId} not found");
        Activity.Current?.SetTag("supporthub.conversation_id", message.ConversationId);
        Activity.Current?.SetTag("supporthub.message_id", message.Id);
        Activity.Current?.SetTag("supporthub.channel", message.Channel.ToString());
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["ConversationId"] = message.ConversationId,
            ["MessageId"] = message.Id,
            ["Channel"] = message.Channel.ToString()
        });
        if (message.DeliveryStatus == DeliveryStatus.Sent)
        {
            return;
        }

        var conversation = await conversations.GetAsync(message.ConversationId, cancellationToken)
                           ?? throw new InvalidOperationException($"Conversation {message.ConversationId} not found");

        var window = ReplyWindow.For(conversation.Channel, conversation.LastInboundAt, clock.GetUtcNow().UtcDateTime);
        if (message.Template is null && !window.AllowsFreeForm)
        {
            throw new PermanentDeliveryException(WindowClosedError);
        }
        if (!_adapters.TryGetValue(message.Channel, out var adapter))
        {
            throw new InvalidOperationException($"Channel {message.Channel} is not configured");
        }

        var sent = await adapter.SendAsync(
            new OutboundMessage(conversation.ExternalChatId, message.Text, window.State, message.Template), cancellationToken);

        await messages.MarkSentAsync(message.Id, sent.ExternalMessageId, sent.SentAt, cancellationToken);

        logger.LogInformation("Reply {MessageId} sent on {Channel} to conversation {ConversationId} (attempt {Attempt})",
            message.Id, message.Channel.ToString(), message.ConversationId, job.Attempts);
    }

    public async Task OnDeadAsync(Job job, string error, CancellationToken cancellationToken)
    {
        var payload = JobQueue.ReadPayload<SendReplyPayload>(job);
        logger.LogError("Reply {MessageId} could not be delivered: {Error}", payload.MessageId, error);
        await messages.MarkFailedAsync(payload.MessageId, error, cancellationToken);
    }
}
