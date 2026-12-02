using System.Diagnostics;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using SupportHub.Api.Observability;
using SupportHub.Common.Tenancy;

namespace SupportHub.ApiTests;

public sealed class TenantTelemetryTests
{
    private static readonly TenantInfo Bags = new("bags", "Mira Bags", "", "supporthub_bags");

    private sealed class PropertyFactory : ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) =>
            new(name, new ScalarValue(value));
    }

    private static LogEvent Enrich(TenantLogEnricher enricher)
    {
        var logEvent = new LogEvent(DateTimeOffset.UnixEpoch, LogEventLevel.Information, null, new MessageTemplateParser().Parse("Sent"), []);
        enricher.Enrich(logEvent, new PropertyFactory());
        return logEvent;
    }

    [Fact]
    [Trait("Req", "TEN-054")]
    public void Logs_and_spans_inside_a_tenant_carry_its_id()
    {
        var context = new TenantContext();
        var enricher = new TenantLogEnricher(context);
        using var processor = new TenantSpanProcessor(context);
        using var outside = new Activity("outside");
        using var inside = new Activity("inside");

        processor.OnStart(outside);
        Assert.False(Enrich(enricher).Properties.ContainsKey("TenantId"));
        using (context.Enter(Bags))
        {
            processor.OnStart(inside);
            Assert.Equal("bags", ((ScalarValue)Enrich(enricher).Properties["TenantId"]).Value);
        }

        Assert.Equal("bags", inside.GetTagItem("supporthub.tenant"));
        Assert.Null(outside.GetTagItem("supporthub.tenant"));
    }
}
