using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SupportHub.Core.Ai;

namespace SupportHub.UnitTests;

public sealed class NbuExchangeRatesTests
{
    private const string NbuJson = """
        [{"r030":840,"txt":"Долар США","rate":41.5123,"cc":"USD","exchangedate":"04.12.2026","special":null},
         {"r030":978,"txt":"Євро","rate":48.2,"cc":"EUR","exchangedate":"04.12.2026","special":null},
         {"r030":985,"txt":"Злотий","rate":11.3,"cc":"PLN","exchangedate":"04.12.2026","special":null}]
        """;

    // 22:30 UTC on 3 December is already 4 December in Kyiv (UTC+2).
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 3, 22, 30, 0, TimeSpan.Zero));

    [Fact]
    [Trait("Req", "DRF-012")]
    public async Task Returns_the_configured_currencies_for_the_Kyiv_date()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, NbuJson));
        using var rates = Create(handler);

        var result = await rates.GetAsync(CancellationToken.None);

        Assert.Equal(
            [new ExchangeRate("USD", 41.5123m, new DateOnly(2026, 12, 4)), new ExchangeRate("EUR", 48.2m, new DateOnly(2026, 12, 4))],
            result);
        Assert.Equal(
            "https://bank.gov.ua/NBUStatService/v1/statdirectory/exchange?date=20261204&json",
            Assert.Single(handler.Requests).Request.RequestUri!.ToString());
    }

    [Fact]
    [Trait("Req", "DRF-012")]
    public async Task Fetches_once_per_Kyiv_day()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, NbuJson));
        using var rates = Create(handler);

        await rates.GetAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromHours(20));
        await rates.GetAsync(CancellationToken.None);
        Assert.Single(handler.Requests);

        _clock.Advance(TimeSpan.FromHours(5));
        await rates.GetAsync(CancellationToken.None);
        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("date=20261205&json", handler.Requests[1].Request.RequestUri!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "DRF-012")]
    public async Task Failure_keeps_earlier_rates_and_waits_before_retrying()
    {
        var failing = false;
        var handler = new StubHttpHandler(_ => failing ? (HttpStatusCode.ServiceUnavailable, "") : (HttpStatusCode.OK, NbuJson));
        using var rates = Create(handler);
        await rates.GetAsync(CancellationToken.None);

        failing = true;
        _clock.Advance(TimeSpan.FromDays(1));
        var stale = await rates.GetAsync(CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await rates.GetAsync(CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 4), stale[0].Date);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    [Trait("Req", "DRF-012")]
    public async Task First_failure_returns_no_rates()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.InternalServerError, ""));
        using var rates = Create(handler);

        Assert.Empty(await rates.GetAsync(CancellationToken.None));
    }

    [Fact]
    [Trait("Req", "DRF-012")]
    public async Task Disabled_rates_make_no_request()
    {
        var handler = new StubHttpHandler(_ => (HttpStatusCode.OK, NbuJson));
        using var rates = Create(handler, new ExchangeRateOptions { Enabled = false });

        Assert.Empty(await rates.GetAsync(CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    [Trait("Req", "DRF-012")]
    public void Draft_prompt_lists_the_rates_only_when_there_are_some()
    {
        var withRates = DraftPrompts.DraftUser("Customer: up to 500$", [], [new ExchangeRate("USD", 41.5123m, new DateOnly(2026, 12, 4))]);
        var without = DraftPrompts.DraftUser("Customer: up to 500$", [], []);

        Assert.Contains("<exchange_rates source=\"National Bank of Ukraine, official\">\n1 USD = 41.5123 UAH (04.12.2026)\n</exchange_rates>", withRates, StringComparison.Ordinal);
        Assert.DoesNotContain("exchange_rates", without, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-004")]
    public void Draft_prompt_converts_currencies_only_with_the_official_rates()
    {
        var draftSystem = TestTenants.DefaultPrompts().Get(PromptCatalog.DraftSystem);

        Assert.Contains("use only the official rates in", draftSystem, StringComparison.Ordinal);
        Assert.Contains("<exchange_rates> (or a rate given in the sources or shop rules)", draftSystem, StringComparison.Ordinal);
        Assert.Contains("Without a rate for that currency, don't convert, not even through another currency", draftSystem, StringComparison.Ordinal);
        Assert.Contains("don't guess how banks or card providers convert", draftSystem, StringComparison.Ordinal);
    }

    private NbuExchangeRates Create(StubHttpHandler handler, ExchangeRateOptions? options = null) =>
        new(new HttpClient(handler), Options.Create(options ?? new ExchangeRateOptions()), _clock, NullLogger<NbuExchangeRates>.Instance);
}
