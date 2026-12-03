using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using SupportHub.Core.Configuration;

namespace SupportHub.UnitTests;

public sealed class YamlConfigurationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("supporthub-yaml-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static Dictionary<string, string?> Parse(string yaml) =>
        YamlConfigurationParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(yaml)));

    [Fact]
    [Trait("Req", "TEN-014")]
    public void Nested_maps_and_sequences_flatten_like_json_settings()
    {
        var data = Parse("""
            Tenants:
              bags:
                Name: Mira Bags
                Inbox: { DraftDebounce: "00:00:05" }
                Confluence:
                  SpaceKeys: [BAGS, HELP]
                Anthropic:
                  ApiKey: ""
                  MaxTokens: 8000
                  Prices:
                    claude-haiku-5-5: { Input: 0.10 }
            AllowedHosts: "*"
            Tracing:
              OtlpEndpoint:
            """);

        Assert.Equal("Mira Bags", data["Tenants:bags:Name"]);
        Assert.Equal("00:00:05", data["Tenants:bags:Inbox:DraftDebounce"]);
        Assert.Equal("BAGS", data["Tenants:bags:Confluence:SpaceKeys:0"]);
        Assert.Equal("HELP", data["Tenants:bags:Confluence:SpaceKeys:1"]);
        Assert.Equal("", data["Tenants:bags:Anthropic:ApiKey"]);
        Assert.Equal("8000", data["Tenants:bags:Anthropic:MaxTokens"]);
        Assert.Equal("0.10", data["tenants:BAGS:anthropic:prices:claude-haiku-5-5:input"]);
        Assert.Equal("*", data["AllowedHosts"]);
        Assert.Null(data["Tracing:OtlpEndpoint"]);
    }

    [Theory]
    [Trait("Req", "TEN-014")]
    [InlineData("Mongo:\n  Database: a\nmongo:\n  database: b\n")]
    [InlineData("Name: a\nName: b\n")]
    [InlineData("- a\n- b\n")]
    [InlineData("Name: [unclosed\n")]
    public void Invalid_settings_files_are_rejected(string yaml) =>
        Assert.Throws<FormatException>(() => Parse(yaml));

    [Fact]
    [Trait("Req", "TEN-014")]
    public void Yaml_files_replace_json_and_keep_the_override_order()
    {
        File.WriteAllText(Path.Combine(_root, "appsettings.yaml"), "Base: yaml\nEnv: base\nCli: yaml\n");
        File.WriteAllText(Path.Combine(_root, "appsettings.Staging.yaml"), "Env: staging\n");
        File.WriteAllText(Path.Combine(_root, "appsettings.json"), """{ "Json": "read", "Base": "json" }""");

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ContentRootPath = _root,
            EnvironmentName = "Staging",
            Args = ["--Cli=command-line"]
        }).UseYamlAppSettings();
        var configuration = builder.Configuration;

        Assert.Equal("yaml", configuration["Base"]);
        Assert.Equal("staging", configuration["Env"]);
        Assert.Equal("command-line", configuration["Cli"]);
        Assert.Null(configuration["Json"]);
    }

    [Fact]
    [Trait("Req", "TEN-014")]
    public void A_broken_settings_file_stops_startup_naming_the_file()
    {
        var path = Path.Combine(_root, "appsettings.yaml");
        File.WriteAllText(path, "Name: a\nName: b\n");

        var error = Assert.Throws<InvalidDataException>(() => new ConfigurationBuilder().AddYamlFile(path).Build());

        Assert.Contains("appsettings.yaml", error.Message, StringComparison.Ordinal);
    }
}
