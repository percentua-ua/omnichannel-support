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
    ILogger<SendReplyJobHandler> logger) : JobHandler<SendReplyPayload>
{
    internal const string WindowClosedError = "The messaging window closed before the message was sent.";

    private readonly Dictionary<ChannelType, IChannelAdapter> _adapters = adapters.ToDictionary(a => a.Channel);

    public override string JobType => JobTypes.SendReply;

    public override TimeSpan Timeout => TimeSpan.FromSeconds(60);

    protected override async Task HandleAsync(SendReplyPayload payload, Job job, CancellationToken cancellationToken)
    {
        var message = await messages.GetAsync(payload.MessageId, cancellationToken);
        if (message is null)
        {
            // INB-030: the conversation was deleted after the reply was queued; there is nothing left to send.
            logger.LogWarning("Reply {MessageId} no longer exists; not sent", payload.MessageId);
            return;
        }
        using var scope = BeginMessageScope(logger, message);
        if (message.DeliveryStatus == DeliveryStatus.Sent)
        {
            return;
        }

        var conversation = await conversations.GetAsync(message.ConversationId, cancellationToken);
        if (conversation is null)
        {
            logger.LogWarning("Conversation {ConversationId} of reply {MessageId} no longer exists; not sent", message.ConversationId, message.Id);
            return;
        }

        var window = ReplyWindow.For(conversation.Channel, conversation.LastInboundAt, clock.GetUtcNow().UtcDateTime);
        if (message.Template is null && !window.AllowsFreeForm)
        {
            throw new PermanentDeliveryException(WindowClosedError);
        }
        if (!_adapters.TryGetValue(message.Channel, out var adapter) || !adapter.IsEnabled)
        {
            throw new InvalidOperationException($"Channel {message.Channel} is not configured");
        }

        var sent = await adapter.SendAsync(
            new OutboundMessage(conversation.ExternalChatId, message.Text, window.State, message.Template), cancellationToken);

        await messages.MarkSentAsync(message.Id, sent.ExternalMessageId, sent.SentAt, cancellationToken);

        logger.LogInformation("Reply {MessageId} sent on {Channel} to conversation {ConversationId} (attempt {Attempt})",
            message.Id, message.Channel.ToString(), message.ConversationId, job.Attempts);
    }

    protected override async Task OnDeadAsync(SendReplyPayload payload, string error, CancellationToken cancellationToken)
    {
        logger.LogError("Reply {MessageId} could not be delivered: {Error}", payload.MessageId, error);
        await messages.MarkFailedAsync(payload.MessageId, error, cancellationToken);
    }
}
