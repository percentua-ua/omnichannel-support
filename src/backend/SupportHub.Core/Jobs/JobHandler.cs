using System.Diagnostics;
using Microsoft.Extensions.Logging;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Jobs;

/// <summary>
/// Base for job handlers with a typed payload: reads the payload once, so a handler only overrides the typed
/// <see cref="HandleAsync(TPayload, Job, CancellationToken)"/> and, when it has cleanup, <see cref="OnDeadAsync(TPayload, string, CancellationToken)"/>.
/// </summary>
internal abstract class JobHandler<TPayload> : IJobHandler
{
    public abstract string JobType { get; }

    /// <inheritdoc />
    public virtual TimeSpan Timeout => TimeSpan.FromMinutes(2);

    public Task HandleAsync(Job job, CancellationToken cancellationToken) =>
        HandleAsync(JobQueue.ReadPayload<TPayload>(job), job, cancellationToken);

    public Task OnDeadAsync(Job job, string error, CancellationToken cancellationToken) =>
        OnDeadAsync(JobQueue.ReadPayload<TPayload>(job), error, cancellationToken);

    protected abstract Task HandleAsync(TPayload payload, Job job, CancellationToken cancellationToken);

    /// <summary>Called once when the job runs out of attempts; nothing by default.</summary>
    protected virtual Task OnDeadAsync(TPayload payload, string error, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Tags the current trace and opens a log scope with the message's conversation, id and channel.</summary>
    protected static IDisposable? BeginMessageScope(ILogger logger, Message message)
    {
        Activity.Current?.SetTag("supporthub.conversation_id", message.ConversationId);
        Activity.Current?.SetTag("supporthub.message_id", message.Id);
        Activity.Current?.SetTag("supporthub.channel", message.Channel.ToString());
        return logger.BeginScope(new Dictionary<string, object>
        {
            ["ConversationId"] = message.ConversationId,
            ["MessageId"] = message.Id,
            ["Channel"] = message.Channel.ToString()
        });
    }
}
