using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using YamlDotNet.Core;
using YamlDotNet.Serialization;

namespace SupportHub.Core.Ai;

/// <summary>
/// The LLM prompts: defaults from <c>Ai/prompts.yaml</c> next to the app, replaced key by key by the current tenant's
/// optional <c>Assistant:PromptsFile</c>. Every file is read once, when the catalog is created at startup.
/// </summary>
public sealed class PromptCatalog
{
    public const string QueryRewriteSystem = "query_rewrite_system";
    public const string DraftSystem = "draft_system";
    public const string ImageSystem = "image_system";
    public const string ShopRules = "shop_rules";

    private const int MaxFileBytes = 32 * 1024;
    private static readonly IDeserializer Yaml = new DeserializerBuilder().Build();

    private readonly Dictionary<string, string> _defaults;
    private readonly Dictionary<string, Dictionary<string, string>> _overrides = new(StringComparer.Ordinal);
    private readonly ITenantContext _tenantContext;

    public PromptCatalog(TenantSettings tenants, ITenantContext tenantContext)
        : this(Path.Combine(AppContext.BaseDirectory, "Ai", "prompts.yaml"), tenants, tenantContext)
    {
    }

    /// <exception cref="InvalidOperationException">
    /// Every problem found: a missing, oversized or invalid file, an unknown key or an empty value.
    /// </exception>
    internal PromptCatalog(string defaultsFile, TenantSettings tenants, ITenantContext tenantContext)
    {
        _tenantContext = tenantContext;
        var errors = new List<string>();
        _defaults = Read(defaultsFile, knownKeys: null, errors);
        foreach (var tenant in tenants.All.Where(t => t.PromptsFile is not null))
        {
            _overrides[tenant.Id] = Read(tenant.PromptsFile!, _defaults.Keys, errors);
        }
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid prompts:" + string.Concat(errors.Select(e => $"{Environment.NewLine}- {e}")));
        }
    }

    /// <summary>The current tenant's prompt, or the default when its file doesn't set the key.</summary>
    public string Get(string key) =>
        _overrides.TryGetValue(_tenantContext.Current.Id, out var tenantPrompts) && tenantPrompts.TryGetValue(key, out var prompt)
            ? prompt
            : _defaults[key];

    private static Dictionary<string, string> Read(string path, IEnumerable<string>? knownKeys, List<string> errors)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length > MaxFileBytes)
        {
            errors.Add($"'{path}' {(file.Exists ? "is larger than 32 KB" : "doesn't exist")}");
            return [];
        }

        Dictionary<string, string>? prompts;
        try
        {
            prompts = Yaml.Deserialize<Dictionary<string, string>?>(File.ReadAllText(file.FullName));
        }
        catch (YamlException ex)
        {
            errors.Add($"'{path}' is not a YAML map of prompts: {ex.Message}");
            return [];
        }

        prompts ??= [];
        errors.AddRange(prompts.Where(p => string.IsNullOrWhiteSpace(p.Value)).Select(p => $"'{path}': {p.Key} is empty"));
        if (knownKeys is not null)
        {
            errors.AddRange(prompts.Keys.Except(knownKeys).Select(key => $"'{path}': unknown key {key}"));
        }
        else
        {
            errors.AddRange(new[] { QueryRewriteSystem, DraftSystem, ImageSystem, ShopRules }.Except(prompts.Keys).Select(key => $"'{path}': {key} is missing"));
        }
        return prompts;
    }
}
