using Serilog.Core;
using Serilog.Events;
using SupportHub.Common.Helpers;

namespace SupportHub.Api.Observability;

/// <summary>
/// AUTH-009: no log entry carries the hub's <c>?access_token=</c>, even when ASP.NET Core's request logging is turned up
/// (its <c>Request starting</c> line has the path and query string as properties).
/// </summary>
internal sealed class AccessTokenLogMasker : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        var masked = logEvent.Properties
            .Where(p => p.Value is ScalarValue { Value: string text } && !ReferenceEquals(PiiMasker.MaskAccessTokens(text), text))
            .Select(p => new LogEventProperty(p.Key, new ScalarValue(PiiMasker.MaskAccessTokens((string)((ScalarValue)p.Value).Value!))))
            .ToList();
        foreach (var property in masked)
        {
            logEvent.AddOrUpdateProperty(property);
        }
    }
}
