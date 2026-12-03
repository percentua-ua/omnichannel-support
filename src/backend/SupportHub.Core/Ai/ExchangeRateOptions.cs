namespace SupportHub.Core.Ai;

/// <summary>Official NBU exchange rates added to the draft prompt (DRF-012). Shared by all tenants.</summary>
public sealed class ExchangeRateOptions
{
    public const string SectionName = "ExchangeRates";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "https://bank.gov.ua/";
    public IList<string> Currencies { get; set; } = ["USD", "EUR"];
    public TimeSpan RetryAfterFailure { get; set; } = TimeSpan.FromMinutes(10);
}
