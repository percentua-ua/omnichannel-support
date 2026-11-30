using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Infrastructure.Channels.WhatsApp;
using SupportHub.Infrastructure.Jobs;
using SupportHub.Infrastructure.Mongo;

namespace SupportHub.Infrastructure.Inbox;

public enum ReplyOutcome
{
    Queued,
    NotFound,
    NotPending,
    EmptyText,

    /// <summary>The reply window only allows templates or nothing (CHN-062).</summary>
    WindowClosed,

    /// <summary>The template request is invalid; <see cref="ReplyResult.Error"/> says why (CHN-066).</summary>
    InvalidTemplate
}

public sealed record ReplyResult(ReplyOutcome Outcome, Message? Message = null, string? Error = null);

public sealed record SendReplyPayload(string MessageId);

/// <summary>Agent actions on a conversation. Every reply becomes an outbound message plus a <c>send_reply</c> job, atomically.</summary>
public sealed class ReplyService(
    MongoContext context,
    JobQueue jobs,
    WhatsAppTemplateCatalog templates,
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

        var conversation = await context.Conversations.Find(x => x.Id == conversationId).FirstOrDefaultAsync(cancellationToken);
        if (conversation is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }
        if (!WindowOf(conversation).AllowsFreeForm)
        {
            return new ReplyResult(ReplyOutcome.WindowClosed);
        }

        var message = await context.InTransactionAsync(async (session, ct) =>
        {
            await SupersedePendingDraftsAsync(session, conversationId, ct);
            return await QueueOutboundAsync(session, conversation, text, AuthorType.Agent, draftId: null, template: null, ct);
        }, cancellationToken);

        return new ReplyResult(ReplyOutcome.Queued, message);
    }

    /// <summary>CHN-065, CHN-066: a WhatsApp template, allowed in any reply window.</summary>
    public async Task<ReplyResult> SendTemplateAsync(
        string conversationId, string name, string language, IReadOnlyList<string> parameters, CancellationToken cancellationToken)
    {
        var conversation = await context.Conversations.Find(x => x.Id == conversationId).FirstOrDefaultAsync(cancellationToken);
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
        var message = await context.InTransactionAsync(async (session, ct) =>
        {
            await SupersedePendingDraftsAsync(session, conversationId, ct);
            return await QueueOutboundAsync(
                session, conversation, text, AuthorType.Agent, draftId: null, new MessageTemplate(name, language, [.. parameters]), ct);
        }, cancellationToken);

        return new ReplyResult(ReplyOutcome.Queued, message);
    }

    /// <param name="finalText">Edited text; null or unchanged text means the draft is approved as-is.</param>
    public async Task<ReplyResult> ApproveDraftAsync(string draftId, string? finalText, CancellationToken cancellationToken)
    {
        var draft = await context.Drafts.Find(x => x.Id == draftId).FirstOrDefaultAsync(cancellationToken);
        if (draft is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }

        var text = (finalText ?? draft.Text).Trim();
        if (text.Length == 0)
        {
            return new ReplyResult(ReplyOutcome.EmptyText);
        }

        var conversation = await context.Conversations.Find(x => x.Id == draft.ConversationId).FirstOrDefaultAsync(cancellationToken);
        if (conversation is null)
        {
            return new ReplyResult(ReplyOutcome.NotFound);
        }
        if (!WindowOf(conversation).AllowsFreeForm)
        {
            return new ReplyResult(ReplyOutcome.WindowClosed);
        }

        var isEdited = text != draft.Text.Trim();
        return await context.InTransactionAsync(async (session, ct) =>
        {
            var review = await context.Drafts.UpdateOneAsync(
                session,
                x => x.Id == draftId && x.Status == DraftStatus.Pending,
                Builders<Draft>.Update
                    .Set(x => x.Status, isEdited ? DraftStatus.Edited : DraftStatus.Approved)
                    .Set(x => x.FinalText, text)
                    .Set(x => x.ReviewedAt, clock.GetUtcNow().UtcDateTime),
                cancellationToken: ct);
            if (review.ModifiedCount == 0)
            {
                return new ReplyResult(ReplyOutcome.NotPending);
            }

            await SupersedePendingDraftsAsync(session, draft.ConversationId, ct);
            var author = isEdited ? AuthorType.Agent : AuthorType.Ai;
            var message = await QueueOutboundAsync(session, conversation, text, author, draftId, template: null, ct);
            return new ReplyResult(ReplyOutcome.Queued, message);
        }, cancellationToken);
    }

    public async Task<ReplyOutcome> RejectDraftAsync(string draftId, string? reason, CancellationToken cancellationToken)
    {
        var result = await context.Drafts.UpdateOneAsync(
            x => x.Id == draftId && x.Status == DraftStatus.Pending,
            Builders<Draft>.Update
                .Set(x => x.Status, DraftStatus.Rejected)
                .Set(x => x.RejectReason, reason)
                .Set(x => x.ReviewedAt, clock.GetUtcNow().UtcDateTime),
            cancellationToken: cancellationToken);
        if (result.ModifiedCount == 1)
        {
            return ReplyOutcome.Queued;
        }

        var exists = await context.Drafts.Find(x => x.Id == draftId).AnyAsync(cancellationToken);
        return exists ? ReplyOutcome.NotPending : ReplyOutcome.NotFound;
    }

    public async Task<bool> RequestDraftAsync(string conversationId, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == conversationId,
            Builders<Conversation>.Update
                .Set(x => x.DraftDueAt, clock.GetUtcNow().UtcDateTime)
                .Set(x => x.LastDraftError, null),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }

    public async Task<bool> SetStatusAsync(string conversationId, ConversationStatus status, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == conversationId,
            Builders<Conversation>.Update.Set(x => x.Status, status),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }

    public async Task<bool> MarkReadAsync(string conversationId, CancellationToken cancellationToken)
    {
        var result = await context.Conversations.UpdateOneAsync(
            x => x.Id == conversationId,
            Builders<Conversation>.Update.Set(x => x.UnreadCount, 0),
            cancellationToken: cancellationToken);
        return result.MatchedCount == 1;
    }

    private ReplyWindow WindowOf(Conversation conversation) =>
        ReplyWindow.For(conversation.Channel, conversation.LastInboundAt, clock.GetUtcNow().UtcDateTime);

    private async Task<Message> QueueOutboundAsync(
        IClientSessionHandle session,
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
        await context.Messages.InsertOneAsync(session, message, cancellationToken: ct);
        // The job stores the current trace context, so its sending shows up inside this request's trace.
        var job = await jobs.EnqueueAsync(JobTypes.SendReply, new SendReplyPayload(message.Id), session, ct);
        Activity.Current?.SetTag("supporthub.conversation_id", conversation.Id);
        Activity.Current?.SetTag("supporthub.message_id", message.Id);
        logger.LogInformation("Reply {MessageId} by {AuthorType} queued for conversation {ConversationId} as job {JobId}",
            message.Id, author.ToString(), conversation.Id, job.Id);

        await context.Conversations.UpdateOneAsync(
            session,
            x => x.Id == conversation.Id,
            Builders<Conversation>.Update
                .Set(x => x.Status, ConversationStatus.WaitingCustomer)
                .Set(x => x.LastMessageAt, now)
                .Set(x => x.LastMessagePreview, text.Length <= PreviewLength ? text : text[..PreviewLength])
                .Set(x => x.UnreadCount, 0)
                .Set(x => x.DraftDueAt, null),
            cancellationToken: ct);

        return message;
    }

    private Task SupersedePendingDraftsAsync(IClientSessionHandle session, string conversationId, CancellationToken ct) =>
        context.Drafts.UpdateManyAsync(
            session,
            x => x.ConversationId == conversationId && x.Status == DraftStatus.Pending,
            Builders<Draft>.Update.Set(x => x.Status, DraftStatus.Superseded),
            cancellationToken: ct);
}
