using System.Diagnostics;
using MongoDB.Driver;
using OpenTelemetry;

namespace SupportHub.Api.Observability;

/// <summary>
/// NFR-009: a MongoDB span is kept only under a span of the app (a webhook, an API call, a job). MongoDB calls with no
/// parent (job polling, the inbox change stream, health probes) would otherwise start a trace each and bury the real ones.
/// Unmarking the root span here drops it before export, and the default parent-based sampler then drops its command spans.
/// </summary>
internal sealed class MongoRootSpanFilter : BaseProcessor<Activity>
{
    public override void OnStart(Activity data)
    {
        if (data.Source.Name == MongoTelemetry.ActivitySourceName && data.Parent is null && data.ParentSpanId == default)
        {
            data.IsAllDataRequested = false;
            data.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
        }
    }
}
