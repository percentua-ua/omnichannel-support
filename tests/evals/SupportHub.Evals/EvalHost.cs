using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Configuration;
using SupportHub.Core.Http;
using SupportHub.Core.Tenancy;
using YamlDotNet.Serialization;

namespace SupportHub.Evals;

/// <param name="CasesRoot"><c>test-cases/eval-cases</c>.</param>
/// <param name="ResultsRoot"><c>tests/evals/results</c> (gitignored).</param>
/// <param name="BaselineFile"><c>tests/evals/baseline.json</c>.</param>
internal sealed record EvalPaths(string RepositoryRoot, string CasesRoot, string ResultsRoot, string BaselineFile)
{
    public static EvalPaths ForRepository(string root) => new(
        root,
        Path.Combine(root, "test-cases", "eval-cases"),
        Path.Combine(root, "tests", "evals", "results"),
        Path.Combine(root, "tests", "evals", "baseline.json"));

    /// <summary><c>test-cases/eval-cases/judge-rubric.yaml</c> (EVL-060).</summary>
    public string RubricFile => Path.Combine(CasesRoot, Grading.JudgeRubric.FileName);

    /// <summary><c>test-cases/eval-cases/labels.jsonl</c> (EVL-063).</summary>
    public string LabelsFile => Path.Combine(CasesRoot, "labels.jsonl");

    /// <summary><c>tests/evals/judge-calibration.json</c>, next to the baseline (EVL-064).</summary>
    public string CalibrationFile => Path.Combine(Path.GetDirectoryName(BaselineFile)!, "judge-calibration.json");

    /// <summary><c>tests/evals/history/</c>, next to the baseline: committed copies of summary.md written by <c>--archive</c> (EVL-036).</summary>
    public string HistoryRoot => Path.Combine(Path.GetDirectoryName(BaselineFile)!, "history");

    /// <summary>The folder holding <c>SupportHub.slnx</c>, above the app.</summary>
    public static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SupportHub.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root (SupportHub.slnx) not found above " + AppContext.BaseDirectory);
    }
}

/// <summary>Configuration, key, tenants, prompts and the Anthropic client of the runner - without MongoDB (EVL-002).</summary>
internal static class EvalHost
{
    public const string UserSecretsId = "supporthub-api";
    public const string MissingKeyMessage =
        "No Anthropic API key: set Anthropic__ApiKey or Tenants:<id>:Anthropic:ApiKey in the supporthub-api user secrets";

    private static readonly (string Id, string Name, string? PromptsFile)[] EvalTenants =
    [
        ("default", "Default shop", null),
        ("perfume", "Aroma Lane", "samples/perfume-shop/prompts.yaml"),
        ("bags", "Mira Bags", "samples/bags-shop/prompts.yaml")
    ];

    private static readonly IDeserializer PromptsReader = new DeserializerBuilder().Build();
    private static readonly ISerializer PromptsWriter = new SerializerBuilder().Build();

    /// <summary><c>appsettings.yaml</c> next to the app, then the API's user secrets, then environment variables.</summary>
    public static IConfiguration LoadConfiguration()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = AppContext.BaseDirectory })
            .UseYamlAppSettings();
        builder.Configuration.AddUserSecrets(UserSecretsId).AddEnvironmentVariables();
        return builder.Configuration;
    }

    /// <summary>
    /// EVL-003: <c>Anthropic:ApiKey</c>, else <c>Tenants:&lt;id&gt;:Anthropic:ApiKey</c> of <paramref name="keyTenant"/>
    /// (<c>--key-tenant</c>, default <c>Evals:KeyTenant</c>); without one, of the first tenant in key order that has a key.
    /// </summary>
    public static string? ResolveApiKey(IConfiguration configuration, string? keyTenant)
    {
        if (configuration[$"{AnthropicOptions.SectionName}:ApiKey"] is { } key && !string.IsNullOrWhiteSpace(key))
        {
            return key;
        }
        var tenantIds = keyTenant is null
            ? configuration.GetSection(TenantSettings.SectionName).GetChildren().Select(s => s.Key)
            : [keyTenant];
        return tenantIds
            .Select(id => configuration[$"{TenantSettings.SectionName}:{id}:{AnthropicOptions.SectionName}:ApiKey"])
            .FirstOrDefault(k => !string.IsNullOrWhiteSpace(k));
    }

    /// <summary>The <c>Anthropic</c> section with the key and the model overrides of the run (EVL-041).</summary>
    public static AnthropicOptions AnthropicSettings(IConfiguration configuration, EvalOptions options, string apiKey)
    {
        var settings = configuration.GetSection(AnthropicOptions.SectionName).Get<AnthropicOptions>() ?? new AnthropicOptions();
        settings.ApiKey = apiKey;
        settings.Model = options.Model ?? settings.Model;
        settings.FastModel = options.FastModel ?? settings.FastModel;
        return settings;
    }

    /// <summary>
    /// The eval tenants (<c>default</c>, <c>perfume</c>, <c>bags</c>), each with a database that is never opened and the
    /// prompts file from <paramref name="promptFiles"/> (EVL-012).
    /// </summary>
    public static TenantSettings Tenants(string repositoryRoot, IReadOnlyDictionary<string, string?> promptFiles)
    {
        var settings = new Dictionary<string, string?>();
        foreach (var (id, name, _) in EvalTenants)
        {
            settings[$"Tenants:{id}:Name"] = name;
            settings[$"Tenants:{id}:Mongo:Database"] = $"supporthub_eval_{id}";
            settings[$"Tenants:{id}:Assistant:PromptsFile"] = promptFiles.GetValueOrDefault(id);
        }
        return TenantSettings.Load(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), repositoryRoot);
    }

    /// <summary>
    /// The prompts file per tenant: its shop file, or with a variant (EVL-040) the shop file's keys overridden by the
    /// variant's, written to <paramref name="mergedFolder"/>; <c>default</c> gets the variant file as it is.
    /// </summary>
    /// <exception cref="InvalidOperationException"><c>PromptCatalog</c>'s errors for an invalid variant file.</exception>
    public static Dictionary<string, string?> PromptFiles(string repositoryRoot, string? variantFile, string mergedFolder)
    {
        var files = EvalTenants.ToDictionary(t => t.Id, t => t.PromptsFile is null ? null : Path.GetFullPath(t.PromptsFile, repositoryRoot));
        if (variantFile is null)
        {
            return files;
        }

        var variant = Path.GetFullPath(variantFile);
        // Checked as a tenant file first, so an invalid variant fails with PromptCatalog's own error list.
        _ = new PromptCatalog(Tenants(repositoryRoot, new Dictionary<string, string?> { ["default"] = variant }), new TenantContext());

        Directory.CreateDirectory(mergedFolder);
        var variantPrompts = ReadPrompts(variant);
        return files.ToDictionary(f => f.Key, string? (f) => f.Value is null ? variant : Merge(f.Key, f.Value));

        string Merge(string id, string shopFile)
        {
            var merged = ReadPrompts(shopFile).ExceptBy(variantPrompts.Keys, p => p.Key).Concat(variantPrompts).ToDictionary();
            var mergedFile = Path.Combine(mergedFolder, $"{id}.yaml");
            File.WriteAllText(mergedFile, PromptsWriter.Serialize(merged));
            return mergedFile;
        }
    }

    public static ServiceProvider Services(IConfiguration configuration, AnthropicOptions anthropic, HttpMessageHandler? handler)
    {
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddConfiguration(configuration.GetSection("Logging")).AddSimpleConsole(o => o.SingleLine = true))
            .AddSingleton(Options.Create(anthropic));
        var http = services.AddHttpClient<AnthropicClient>().ForSingletonConsumers();
        if (handler is not null)
        {
            http.ConfigurePrimaryHttpMessageHandler(() => handler);
        }
        http.AddSlowApiResilienceHandler();
        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string> ReadPrompts(string file) =>
        PromptsReader.Deserialize<Dictionary<string, string>?>(File.ReadAllText(file)) ?? [];
}
