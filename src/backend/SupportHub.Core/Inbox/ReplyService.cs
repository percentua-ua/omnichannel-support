using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SupportHub.Common.Enums;
using SupportHub.Common.Extensions;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.DataLayer.Entities;
using SupportHub.DataLayer.Repositories;
using SupportHub.DataLayer.Transactions;

namespace SupportHub.Core.Inbox;

public sealed record ReplyResult(ReplyOutcome Outcome, Message? Message = null, string? Error = null);

public sealed record SendReplyPayload(string MessageId);

/// <summary>Operator actions on a conversation. Every reply becomes an outbound message plus a <c>send_reply</c> job, atomically.</summary>
public sealed class ReplyService(
    IUnitOfWork unitOfWork,
    IConversationRepository conversations,
    IMessageRepository messages,
    IDraftRepository drafts,
    JobQueue jobs,
    IMessageTemplateCatalog templates,
    TimeProvider clock,
    ILogger<ReplyService> logger)
{
    private const int PreviewLength = 200;

    public async Task<ReplyResult> SendManualAsync(string conversationId, string text, CancellationToken cancellationToken)
    {
        text = text.Trim();
        if (text.Length == 0)
        {
            return new ReplyResult(ReplyOutcome.EmptyText);
        }

        var conversation = await conversations.GetAsync(conversationId, cancellationToken);
        if (conversation is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }
        if (!WindowOf(conversation).AllowsFreeForm)
        {
            return new ReplyResult(ReplyOutcome.WindowClosed);
        }

        var message = await unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            await drafts.MarkPendingObsoleteAsync(conversationId, session, ct);
            return await QueueOutboundAsync(session, conversation, text, AuthorType.Operator, draftId: null, template: null, ct);
        }, cancellationToken);

        return new ReplyResult(ReplyOutcome.Queued, message);
    }

    /// <summary>CHN-065, CHN-066: a WhatsApp template, allowed in any reply window.</summary>
    public async Task<ReplyResult> SendTemplateAsync(
        string conversationId, string name, string language, IReadOnlyList<string> parameters, CancellationToken cancellationToken)
    {
        var conversation = await conversations.GetAsync(conversationId, cancellationToken);
        if (conversation is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }
        if (conversation.Channel != ChannelType.WhatsApp)
        {
            return new ReplyResult(ReplyOutcome.InvalidTemplate, Error: "Templates can only be sent to WhatsApp conversations.");
        }

        var template = await templates.FindAsync(name, language, cancellationToken);
        if (template is null)
        {
            return new ReplyResult(ReplyOutcome.InvalidTemplate, Error: $"Template '{name}' ({language}) is not an approved template.");
        }
        if (parameters.Count != template.ParameterCount)
        {
            return new ReplyResult(ReplyOutcome.InvalidTemplate,
                Error: $"Template '{name}' needs {template.ParameterCount} parameters, got {parameters.Count}.");
        }

        var text = template.Render(parameters);
        var message = await unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            await drafts.MarkPendingObsoleteAsync(conversationId, session, ct);
            return await QueueOutboundAsync(
                session, conversation, text, AuthorType.Operator, draftId: null, new MessageTemplate(name, language, [.. parameters]), ct);
        }, cancellationToken);

        return new ReplyResult(ReplyOutcome.Queued, message);
    }

    /// <param name="finalText">Edited text; null or unchanged text means the draft is approved as-is.</param>
    public async Task<ReplyResult> ApproveDraftAsync(string draftId, string? finalText, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetAsync(draftId, cancellationToken);
        if (draft is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }

        var text = (finalText ?? draft.Text).Trim();
        if (text.Length == 0)
        {
            return new ReplyResult(ReplyOutcome.EmptyText);
        }

        var conversation = await conversations.GetAsync(draft.ConversationId, cancellationToken);
        if (conversation is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }
        if (!WindowOf(conversation).AllowsFreeForm)
        {
            return new ReplyResult(ReplyOutcome.WindowClosed);
        }

        var isEdited = text != draft.Text.Trim();
        return await unitOfWork.InTransactionAsync(async (session, ct) =>
        {
            var status = isEdited ? DraftStatus.Edited : DraftStatus.Approved;
            if (!await drafts.TryApproveAsync(draftId, status, text, clock.GetUtcNow().UtcDateTime, session, ct))
            {
                return new ReplyResult(ReplyOutcome.NotPending);
            }

            await drafts.MarkPendingObsoleteAsync(draft.ConversationId, session, ct);
            var author = isEdited ? AuthorType.Operator : AuthorType.Ai;
            var message = await QueueOutboundAsync(session, conversation, text, author, draftId, template: null, ct);
            return new ReplyResult(ReplyOutcome.Queued, message);
        }, cancellationToken);
    }

    public async Task<ReplyOutcome> RejectDraftAsync(string draftId, string? reason, CancellationToken cancellationToken)
    {
        if (await drafts.TryRejectAsync(draftId, reason, clock.GetUtcNow().UtcDateTime, cancellationToken))
        {
            return ReplyOutcome.Queued;
        }

        return await drafts.ExistsAsync(draftId, cancellationToken) ? ReplyOutcome.NotPending : ReplyOutcome.NotFound;
    }

    public Task<bool> RequestDraftAsync(string conversationId, CancellationToken cancellationToken) =>
        conversations.ScheduleDraftAsync(conversationId, clock.GetUtcNow().UtcDateTime, cancellationToken);

    public Task<bool> SetStatusAsync(string conversationId, ConversationStatus status, CancellationToken cancellationToken) =>
        conversations.SetStatusAsync(conversationId, status, cancellationToken);

    public Task<bool> MarkReadAsync(string conversationId, CancellationToken cancellationToken) =>
        conversations.MarkReadAsync(conversationId, cancellationToken);

    private ReplyWindow WindowOf(Conversation conversation) =>
        ReplyWindow.For(conversation.Channel, conversation.LastInboundAt, clock.GetUtcNow().UtcDateTime);

    private async Task<Message> QueueOutboundAsync(
        IDbSession session,
        Conversation conversation,
        string text,
        AuthorType author,
        string? draftId,
        MessageTemplate? template,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var message = new Message
        {
            ConversationId = conversation.Id,
            Channel = conversation.Channel,
            Direction = MessageDirection.Outbound,
            AuthorType = author,
            Text = text,
            SentAt = now,
            CreatedAt = now,
            DeliveryStatus = DeliveryStatus.Pending,
            DraftId = draftId,
            Template = template
        };
        await messages.InsertAsync(message, session, ct);
        // The job stores the current trace context, so its sending shows up inside this request's trace.
        var job = await jobs.EnqueueAsync(JobTypes.SendReply, new SendReplyPayload(message.Id), session, ct, conversationId: message.ConversationId);
        Activity.Current?.SetTag("supporthub.conversation_id", conversation.Id);
        Activity.Current?.SetTag("supporthub.message_id", message.Id);
        logger.LogInformation("Reply {MessageId} by {AuthorType} queued for conversation {ConversationId} as job {JobId}",
            message.Id, author.ToString(), conversation.Id, job.Id);

        await conversations.RecordOutboundAsync(conversation.Id, now, text.Truncate(PreviewLength), session, ct);
        return message;
    }
}
