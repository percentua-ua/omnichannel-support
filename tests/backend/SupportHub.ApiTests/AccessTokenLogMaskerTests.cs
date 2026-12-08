using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using SupportHub.Api.Observability;

namespace SupportHub.ApiTests;

public sealed class AccessTokenLogMaskerTests
{
    [Fact]
    [Trait("Req", "AUTH-009")]
    public void The_request_line_of_a_hub_call_loses_its_access_token()
    {
        var logEvent = new LogEvent(DateTimeOffset.UnixEpoch, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse("Request starting {Path}{QueryString}"),
            [
                new LogEventProperty("Path", new ScalarValue("/hubs/t/perfume/inbox")),
                new LogEventProperty("QueryString", new ScalarValue("?id=1&access_token=secret-token-value")),
                new LogEventProperty("StatusCode", new ScalarValue(101))
            ]);

        new AccessTokenLogMasker().Enrich(logEvent, null!);

        Assert.Equal("Request starting \"/hubs/t/perfume/inbox\"\"?id=1&access_token=***\"", logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(101, ((ScalarValue)logEvent.Properties["StatusCode"]).Value);
    }

    [Fact]
    [Trait("Req", "AUTH-009")]
    public async Task The_app_registers_the_masker_for_serilog()
    {
        await using var app = new ApiFactory();

        Assert.Contains(app.Services.GetServices<ILogEventEnricher>(), e => e is AccessTokenLogMasker);
    }
}
