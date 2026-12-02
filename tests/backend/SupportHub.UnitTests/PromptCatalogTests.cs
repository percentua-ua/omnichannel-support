using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Tenancy;

namespace SupportHub.UnitTests;

public sealed class PromptCatalogTests : IDisposable
{
    private static readonly string DefaultsFile = Path.Combine(AppContext.BaseDirectory, "Ai", "prompts.yaml");
    private readonly string _folder = Directory.CreateTempSubdirectory("supporthub-prompts-").FullName;
    private readonly TenantContext _tenantContext = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    [Trait("Req", "AST-040")]
    public void A_tenant_file_overrides_its_keys_and_the_rest_fall_back_to_the_defaults()
    {
        var tenants = Tenants(("shop-a", Write("a.yaml", "shop_rules: |-\n  - Invented rule A.\ndraft_system: Invented draft prompt.\n")), ("shop-b", null));
        var catalog = new PromptCatalog(DefaultsFile, tenants, _tenantContext);
        var defaults = new PromptCatalog(DefaultsFile, TenantSettings.None, _tenantContext);

        using (_tenantContext.Enter(tenants.Find("shop-b")!))
        {
            Assert.Equal(defaults.Get(PromptCatalog.DraftSystem), catalog.Get(PromptCatalog.DraftSystem));
            Assert.Equal(defaults.Get(PromptCatalog.ShopRules), catalog.Get(PromptCatalog.ShopRules));
        }
        using (_tenantContext.Enter(tenants.Find("shop-a")!))
        {
            Assert.Equal("- Invented rule A.", catalog.Get(PromptCatalog.ShopRules));
            Assert.Equal("Invented draft prompt.", catalog.Get(PromptCatalog.DraftSystem));
            Assert.Equal(defaults.Get(PromptCatalog.QueryRewriteSystem), catalog.Get(PromptCatalog.QueryRewriteSystem));
        }
    }

    [Theory]
    [Trait("Req", "AST-040")]
    [Trait("Req", "TEN-010")]
    [InlineData("shop_rule: |-\n  - Misspelled key.\n", "unknown key shop_rule")]
    [InlineData("shop_rules: \"  \"\n", "shop_rules is empty")]
    [InlineData("shop_rules: [unclosed\n", "is not a YAML map of prompts")]
    [InlineData("- a list\n- not a map\n", "is not a YAML map of prompts")]
    public void An_invalid_tenant_file_fails_with_the_problem(string yaml, string problem)
    {
        var tenants = Tenants(("shop-a", Write("a.yaml", yaml)));

        var error = Assert.Throws<InvalidOperationException>(() => new PromptCatalog(DefaultsFile, tenants, _tenantContext));

        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-040")]
    [Trait("Req", "TEN-010")]
    public void A_missing_or_oversized_tenant_file_fails()
    {
        var oversized = Write("big.yaml", "shop_rules: " + new string('x', 33 * 1024) + "\n");
        var tenants = Tenants(("shop-a", Path.Combine(_folder, "missing.yaml")), ("shop-b", oversized));

        var error = Assert.Throws<InvalidOperationException>(() => new PromptCatalog(DefaultsFile, tenants, _tenantContext));

        Assert.Contains("missing.yaml' doesn't exist", error.Message, StringComparison.Ordinal);
        Assert.Contains("big.yaml' is larger than 32 KB", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-040")]
    public void Every_default_prompt_is_set()
    {
        var catalog = new PromptCatalog(DefaultsFile, Tenants(("shop-a", null)), _tenantContext);
        using var entered = _tenantContext.Enter(new TenantInfo("shop-a", "Shop", "", "db"));

        foreach (var key in new[] { PromptCatalog.QueryRewriteSystem, PromptCatalog.DraftSystem, PromptCatalog.ImageSystem, PromptCatalog.ShopRules })
        {
            Assert.False(string.IsNullOrWhiteSpace(catalog.Get(key)), key);
        }
    }

    [Fact]
    [Trait("Req", "AST-040")]
    public void A_defaults_file_without_a_prompt_fails() =>
        Assert.Contains("draft_system is missing",
            Assert.Throws<InvalidOperationException>(() => new PromptCatalog(Write("defaults.yaml", "shop_rules: x\n"), TenantSettings.None, _tenantContext)).Message,
            StringComparison.Ordinal);

    /// <summary>
    /// Pins the exact default prompt text, so moving or editing the YAML can't change what customers get by accident
    /// (and the cached prompt prefix stays byte-stable). After a deliberate prompt change, update the hashes.
    /// </summary>
    [Theory]
    [Trait("Req", "AST-040")]
    [InlineData(PromptCatalog.QueryRewriteSystem, "b54c9175a49ee89523928f0080acce60b937de7df83d22ee0c7008585de36f85")]
    [InlineData(PromptCatalog.DraftSystem, "8547cced18df70127abeb9e1d6983396f4960ec5ecea8335635c6876dcf404ca")]
    [InlineData(PromptCatalog.ImageSystem, "b44695c6d6d82dc96f3e999b8360324815c8e004b4730c3afc7e6d2cd1c2ffd6")]
    public void Default_prompt_text_is_unchanged(string key, string sha256)
    {
        var catalog = new PromptCatalog(DefaultsFile, Tenants(("shop-a", null)), _tenantContext);
        using var entered = _tenantContext.Enter(new TenantInfo("shop-a", "Shop", "", "db"));

        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(catalog.Get(key)))));
    }

    [Fact]
    [Trait("Req", "AST-040")]
    public void Each_sample_shop_gets_its_own_rules_after_the_shared_ones()
    {
        var tenants = Tenants(
            ("perfume", RepositoryPaths.Combine("samples", "perfume-shop", "prompts.yaml")),
            ("bags", RepositoryPaths.Combine("samples", "bags-shop", "prompts.yaml")));
        var catalog = new PromptCatalog(DefaultsFile, tenants, _tenantContext);

        string Prompt(string id)
        {
            using (_tenantContext.Enter(tenants.Find(id)!))
            {
                return string.Join("\n", DraftPrompts.DraftSystemBlocks(catalog));
            }
        }
        var perfume = Prompt("perfume");
        var bags = Prompt("bags");

        string[] perfumeRules = ["Never give medical advice", "counterfeit or damaged goods"];
        string[] bagsRules = ["fake or not genuine leather", "care and cleaning advice", "repair, warranty or exchange", "gender or age"];
        foreach (var rule in perfumeRules)
        {
            Assert.Contains(rule, perfume, StringComparison.Ordinal);
            Assert.DoesNotContain(rule, bags, StringComparison.Ordinal);
        }
        foreach (var rule in bagsRules)
        {
            Assert.Contains(rule, bags, StringComparison.Ordinal);
            Assert.DoesNotContain(rule, perfume, StringComparison.Ordinal);
        }
        Assert.All([perfume, bags], prompt => Assert.Contains("Answer only with facts found in the provided <sources>", prompt, StringComparison.Ordinal));
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static TenantSettings Tenants(params (string Id, string? PromptsFile)[] tenants)
    {
        var settings = new Dictionary<string, string?>();
        foreach (var (id, promptsFile) in tenants)
        {
            settings[$"Tenants:{id}:Name"] = $"Shop {id}";
            settings[$"Tenants:{id}:Mongo:Database"] = $"supporthub_{id.Replace('-', '_')}";
            settings[$"Tenants:{id}:Assistant:PromptsFile"] = promptsFile;
        }
        return TenantSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), AppContext.BaseDirectory);
    }
}
