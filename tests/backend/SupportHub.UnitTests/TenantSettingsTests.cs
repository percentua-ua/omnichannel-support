using Microsoft.Extensions.Configuration;
using SupportHub.Core.Tenancy;

namespace SupportHub.UnitTests;

public sealed class TenantSettingsTests
{
    private static Dictionary<string, string?> Valid() => new()
    {
        ["Tenants:perfume:Name"] = "Aroma Lane",
        ["Tenants:perfume:Mongo:Database"] = "supporthub_perfume",
        ["Tenants:bags:Name"] = "Mira Bags",
        ["Tenants:bags:Mongo:Database"] = "supporthub_bags"
    };

    private static TenantSettings Load(Dictionary<string, string?> settings) =>
        TenantSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), AppContext.BaseDirectory);

    private static string Error(Dictionary<string, string?> settings) =>
        Assert.Throws<InvalidOperationException>(() => Load(settings)).Message;

    private static Dictionary<string, string?> With(params (string Key, string? Value)[] changes)
    {
        var settings = Valid();
        foreach (var (key, value) in changes)
        {
            settings[key] = value;
        }
        return settings;
    }

    [Fact]
    [Trait("Req", "TEN-001")]
    public void Configured_tenants_are_loaded_and_found_by_exact_id()
    {
        var tenants = Load(Valid());

        Assert.Equal(["bags", "perfume"], tenants.All.Select(t => t.Id).Order());
        Assert.Equal("supporthub_bags", tenants.Find("bags")!.Database);
        Assert.Null(tenants.Find("Bags"));
    }

    [Theory]
    [Trait("Req", "TEN-002")]
    [InlineData("Shop")]
    [InlineData("p")]
    [InlineData("9shop")]
    public void An_invalid_tenant_id_stops_startup(string id)
    {
        var settings = Valid();
        settings[$"Tenants:{id}:Name"] = "Invented";
        settings[$"Tenants:{id}:Mongo:Database"] = "supporthub_invented";

        Assert.Contains($"Tenant id '{id}'", Error(settings), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "TEN-002")]
    public void The_id_meta_is_reserved() =>
        Assert.Contains("'meta' is reserved", Error(With(("Tenants:meta:Name", "Meta"), ("Tenants:meta:Mongo:Database", "supporthub_meta"))), StringComparison.Ordinal);

    [Fact]
    [Trait("Req", "TEN-003")]
    public void No_tenants_stops_startup() =>
        Assert.Contains("No tenants configured", Error([]), StringComparison.Ordinal);

    [Fact]
    [Trait("Req", "TEN-004")]
    public void A_missing_or_duplicate_name_stops_startup()
    {
        Assert.Contains("Tenants:bags:Name is required", Error(With(("Tenants:bags:Name", null))), StringComparison.Ordinal);
        Assert.Contains("have the same Name", Error(With(("Tenants:bags:Name", "aroma lane"))), StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Req", "TEN-005")]
    [InlineData("supporthub.bags", "contains one of")]
    [InlineData("admin", "is reserved")]
    [InlineData("supporthub_system", "is reserved")]
    [InlineData("SUPPORTHUB_PERFUME", "have the same Mongo:Database")]
    [InlineData("", "Tenants:bags:Mongo:Database is required")]
    public void An_invalid_or_duplicate_database_stops_startup(string database, string problem) =>
        Assert.Contains(problem, Error(With(("Tenants:bags:Mongo:Database", database))), StringComparison.Ordinal);

    [Fact]
    [Trait("Req", "TEN-006")]
    public void Two_tenants_with_the_same_meta_recipient_stop_startup_without_showing_it()
    {
        var error = Error(With(("Tenants:perfume:Instagram:AccountId", "17841400000000009"), ("Tenants:bags:Instagram:AccountId", "17841400000000009")));

        Assert.Contains("have the same Instagram:AccountId", error, StringComparison.Ordinal);
        Assert.DoesNotContain("17841400000000009", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "TEN-008")]
    public void Every_problem_is_reported_at_once()
    {
        var error = Error(With(("Tenants:bags:Name", ""), ("Tenants:bags:Mongo:Database", "admin")));

        Assert.Contains("Tenants:bags:Name is required", error, StringComparison.Ordinal);
        Assert.Contains("is reserved", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "TEN-011")]
    public void An_invalid_icon_file_or_a_long_description_stops_startup()
    {
        var notSvg = Path.Combine(Path.GetTempPath(), $"supporthub-icon-{Guid.NewGuid():N}.svg");
        File.WriteAllText(notSvg, "<html>not an icon</html>");
        try
        {
            Assert.Contains("is not an SVG image", Error(With(("Tenants:bags:IconFile", notSvg))), StringComparison.Ordinal);
            Assert.Contains("doesn't exist", Error(With(("Tenants:bags:IconFile", notSvg + ".missing"))), StringComparison.Ordinal);
            Assert.Contains("Description is longer than 300", Error(With(("Tenants:bags:Description", new string('x', 301)))), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(notSvg);
        }
    }

    [Fact]
    [Trait("Req", "TEN-011")]
    public void The_sample_icons_are_accepted()
    {
        var tenants = Load(With(
            ("Tenants:perfume:IconFile", RepositoryPaths.Combine("samples", "perfume-shop", "icon.svg")),
            ("Tenants:bags:IconFile", RepositoryPaths.Combine("samples", "bags-shop", "icon.svg"))));

        Assert.All(tenants.All, t => Assert.StartsWith("<svg", t.IconSvg!.TrimStart(), StringComparison.Ordinal));
    }
}
