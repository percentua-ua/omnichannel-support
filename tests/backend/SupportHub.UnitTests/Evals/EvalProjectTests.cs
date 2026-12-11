using System.Reflection;
using Microsoft.Extensions.Configuration;
using SupportHub.Core.Configuration;
using SupportHub.Evals;

namespace SupportHub.UnitTests.Evals;

public sealed class EvalProjectTests
{
    private static readonly string[] SharedAnthropicKeys = ["Model", "FastModel", "FastModelEffort", "MaxTokens", "Prices"];

    [Fact]
    [Trait("Req", "EVL-001")]
    public void The_solution_builds_the_runner_but_it_is_not_a_test_project()
    {
        var solution = File.ReadAllText(RepositoryPaths.Combine("SupportHub.slnx"));
        var project = File.ReadAllText(RepositoryPaths.Combine("tests", "evals", "SupportHub.Evals", "SupportHub.Evals.csproj"));
        var assembly = typeof(EvalHost).Assembly;

        Assert.Matches(@"<Folder Name=""/tests/evals/"">\s*<Project Path=""tests/evals/SupportHub.Evals/SupportHub.Evals.csproj"" />", solution);
        Assert.Contains("<IsTestProject>false</IsTestProject>", project, StringComparison.Ordinal);
        Assert.DoesNotMatch("(?i)xunit|mstest|nunit|Microsoft.NET.Test.Sdk|Microsoft.Testing", project);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(
            assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static)),
            m => m.GetCustomAttributes().Any(a => a.GetType().Name is "FactAttribute" or "TheoryAttribute"));
    }

    [Fact]
    [Trait("Req", "EVL-006")]
    public void Runner_models_and_prices_equal_every_api_tenant()
    {
        var api = new ConfigurationBuilder().AddYamlFile(RepositoryPaths.Combine("src", "backend", "SupportHub.Api", "appsettings.yaml")).Build();
        var evals = new ConfigurationBuilder().AddYamlFile(EvalFixture.SettingsFile).Build();

        Assert.NotEmpty(api.GetSection("Tenants").GetChildren());
        Assert.Empty(Differences(api, evals));
    }

    [Fact]
    [Trait("Req", "EVL-006")]
    public void A_different_runner_model_is_reported_with_both_values()
    {
        var api = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenants:perfume:Anthropic:Model"] = "claude-sonnet-5-5"
        }).Build();
        var evals = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Anthropic:Model"] = "claude-sonnet-5-6"
        }).Build();

        var difference = Assert.Single(Differences(api, evals));

        Assert.Equal("Anthropic:Model: tenant perfume has 'claude-sonnet-5-5', the runner has 'claude-sonnet-5-6'", difference);
    }

    private static List<string> Differences(IConfiguration api, IConfiguration evals)
    {
        var runner = Flatten(evals.GetSection("Anthropic"));
        var differences = new List<string>();
        foreach (var tenant in api.GetSection("Tenants").GetChildren())
        {
            var production = Flatten(tenant.GetSection("Anthropic"));
            foreach (var key in production.Keys.Union(runner.Keys).Order(StringComparer.Ordinal))
            {
                var expected = production.GetValueOrDefault(key);
                var actual = runner.GetValueOrDefault(key);
                if (expected != actual)
                {
                    differences.Add($"Anthropic:{key}: tenant {tenant.Key} has '{expected}', the runner has '{actual}'");
                }
            }
        }
        return differences;
    }

    /// <summary>The shared keys of an <c>Anthropic</c> section, nested prices flattened (<c>Prices:claude-sonnet-5-5:Input</c>).</summary>
    private static Dictionary<string, string?> Flatten(IConfigurationSection section) =>
        section.AsEnumerable(makePathsRelative: true)
            .Where(e => e.Value is not null && SharedAnthropicKeys.Contains(e.Key.Split(':')[0]))
            .ToDictionary(e => e.Key, e => e.Value, StringComparer.OrdinalIgnoreCase);
}
