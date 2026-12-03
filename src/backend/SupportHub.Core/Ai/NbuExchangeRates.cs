using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Extensions;

namespace SupportHub.Core.Ai;

public sealed record ExchangeRate(string Currency, decimal UahPerUnit, DateOnly Date);

/// <summary>
/// Official National Bank of Ukraine rates for the draft prompt (DRF-012): fetched at most once per Kyiv day. When a
/// fetch fails, the last fetched rates (with their own date) or none are returned and the next try waits
/// <see cref="ExchangeRateOptions.RetryAfterFailure"/>, so an NBU outage never blocks or slows every draft.
/// </summary>
public sealed class NbuExchangeRates(HttpClient http, IOptions<ExchangeRateOptions> options, TimeProvider clock, ILogger<NbuExchangeRates> logger)
    : IDisposable
{
    private static readonly TimeZoneInfo Kyiv = FindKyiv();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IReadOnlyList<ExchangeRate> _rates = [];
    private DateOnly? _fetchedFor;
    private DateTimeOffset _retryAt = DateTimeOffset.MinValue;

    public async Task<IReadOnlyList<ExchangeRate>> GetAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled || settings.Currencies.Count == 0)
        {
            return [];
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Kyiv).DateTime);
        if (_fetchedFor == today || now < _retryAt)
        {
            return _rates;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_fetchedFor == today || now < _retryAt)
            {
                return _rates;
            }
            try
            {
                var url = new Uri(new Uri(settings.BaseUrl.WithTrailingSlash()),
                    $"NBUStatService/v1/statdirectory/exchange?date={today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}&json");
                var rows = await http.GetFromJsonAsync<List<NbuRate>>(url, cancellationToken) ?? [];
                var rates = settings.Currencies
                    .Select(code => rows.Find(row => string.Equals(row.CurrencyCode, code, StringComparison.OrdinalIgnoreCase)))
                    .OfType<NbuRate>()
                    .Where(row => row.Rate > 0)
                    .Select(row => new ExchangeRate(row.CurrencyCode.ToUpperInvariant(), row.Rate, ParseDate(row.ExchangeDate) ?? today))
                    .ToList();
                if (rates.Count == 0)
                {
                    throw new JsonException($"no rates for {string.Join(", ", settings.Currencies)}");
                }
                _rates = rates;
                _fetchedFor = today;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException
                                       || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                _retryAt = now + settings.RetryAfterFailure;
                logger.LogWarning(ex, "NBU exchange rates for {Date} unavailable; drafts use {RateCount} earlier rate(s) until a retry after {RetryAt}",
                    today, _rates.Count, _retryAt);
            }
            return _rates;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private static DateOnly? ParseDate(string value) =>
        DateOnly.TryParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static TimeZoneInfo FindKyiv()
    {
        foreach (var id in new[] { "Europe/Kyiv", "Europe/Kiev", "FLE Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            {
                return zone;
            }
        }
        return TimeZoneInfo.Utc;
    }

    private sealed record NbuRate(
        [property: JsonPropertyName("cc")] string CurrencyCode,
        [property: JsonPropertyName("rate")] decimal Rate,
        [property: JsonPropertyName("exchangedate")] string ExchangeDate);
}
