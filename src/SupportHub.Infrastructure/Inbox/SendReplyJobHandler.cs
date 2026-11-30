using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Jobs;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Inbox;

internal sealed class SendReplyJobHandler(
    MongoContext context,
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
        var message = await context.Messages.Find(x => x.Id == payload.MessageId).FirstOrDefaultAsync(cancellationToken)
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

        var conversation = await context.Conversations.Find(x => x.Id == message.ConversationId).FirstOrDefaultAsync(cancellationToken)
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

        await context.Messages.UpdateOneAsync(
            x => x.Id == message.Id,
            Builders<Message>.Update
                .Set(x => x.ExternalId, sent.ExternalMessageId)
                .Set(x => x.SentAt, sent.SentAt)
                .Set(x => x.DeliveryStatus, DeliveryStatus.Sent)
                .Set(x => x.DeliveryError, null),
            cancellationToken: cancellationToken);

        logger.LogInformation("Reply {MessageId} sent on {Channel} to conversation {ConversationId} (attempt {Attempt})",
            message.Id, message.Channel.ToString(), message.ConversationId, job.Attempts);
    }

    public async Task OnDeadAsync(Job job, string error, CancellationToken cancellationToken)
    {
        var payload = JobQueue.ReadPayload<SendReplyPayload>(job);
        logger.LogError("Reply {MessageId} could not be delivered: {Error}", payload.MessageId, error);
        await context.Messages.UpdateOneAsync(
            x => x.Id == payload.MessageId,
            Builders<Message>.Update
                .Set(x => x.DeliveryStatus, DeliveryStatus.Failed)
                .Set(x => x.DeliveryError, error),
            cancellationToken: cancellationToken);
    }
}
