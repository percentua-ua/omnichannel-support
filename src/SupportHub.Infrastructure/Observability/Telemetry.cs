using System.Diagnostics;

namespace SupportHub.Infrastructure.Observability;

/// <summary>
/// Tracing for SupportHub's own operations. Work handed over through MongoDB (a conversation waiting for a draft,
/// a queued job) stores the W3C <c>traceparent</c> of the operation that created it, so the worker that picks it up
/// continues the same trace instead of starting a disconnected one.
/// </summary>
public static class Telemetry
{
    public const string SourceName = "SupportHub";

    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>The current trace context as a W3C <c>traceparent</c> header value, or null when nothing is traced.</summary>
    public static string? CurrentTraceParent() =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null;

    /// <summary>
    /// Starts a span that continues the trace stored in <paramref name="traceParent"/>; without a stored context
    /// it becomes the root of a new trace.
    /// </summary>
    public static Activity? StartFrom(string name, ActivityKind kind, string? traceParent)
    {
        var parent = traceParent is not null && ActivityContext.TryParse(traceParent, null, out var context)
            ? context
            : default;
        return Source.StartActivity(name, kind, parent);
    }
}
