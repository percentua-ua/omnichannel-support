using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Hosting;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SupportHub.Core.Configuration;

/// <summary>
/// Settings files are YAML (TEN-014): <c>appsettings.yaml</c> and <c>appsettings.{Environment}.yaml</c> take the
/// place of the default JSON files, so user secrets, environment variables and the command line still override them.
/// </summary>
public static class YamlConfigurationExtensions
{
    /// <summary>
    /// Puts the YAML files where the host added <c>appsettings.json</c> and <c>appsettings.{Environment}.json</c>
    /// (always next to each other), so user secrets, environment variables and the command line still override them.
    /// </summary>
    public static TBuilder UseYamlAppSettings<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        var sources = builder.Configuration.Sources;
        var position = sources.IndexOf(sources.First(s => s is JsonConfigurationSource { Path: "appsettings.json" }));
        sources.RemoveAt(position); // appsettings.json
        sources.RemoveAt(position); // appsettings.{Environment}.json

        sources.Insert(position, YamlSource("appsettings.yaml"));
        sources.Insert(position + 1, YamlSource($"appsettings.{builder.Environment.EnvironmentName}.yaml"));
        return builder;
    }

    /// <summary>Adds a YAML settings file, resolved like a JSON one (relative paths from the content root).</summary>
    public static IConfigurationBuilder AddYamlFile(this IConfigurationBuilder builder, string path, bool optional = false, bool reloadOnChange = false)
    {
        var source = YamlSource(path, optional, reloadOnChange);
        source.ResolveFileProvider();
        return builder.Add(source);
    }

    private static YamlConfigurationSource YamlSource(string path, bool optional = true, bool reloadOnChange = true) =>
        new() { Path = path, Optional = optional, ReloadOnChange = reloadOnChange };
}

public sealed class YamlConfigurationSource : FileConfigurationSource
{
    public override IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        EnsureDefaults(builder);
        return new YamlConfigurationProvider(this);
    }
}

public sealed class YamlConfigurationProvider(YamlConfigurationSource source) : FileConfigurationProvider(source)
{
    public override void Load(Stream stream) => Data = YamlConfigurationParser.Parse(stream);
}

/// <summary>
/// Flattens a YAML map into configuration keys the way the JSON provider does: nested maps join with <c>:</c>,
/// sequence items are keyed by index, scalars are kept as written. A plain <c>~</c>, <c>null</c> or empty value is null;
/// a quoted <c>""</c> is an empty string.
/// </summary>
internal static class YamlConfigurationParser
{
    public static Dictionary<string, string?> Parse(Stream stream)
    {
        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var yaml = new YamlStream();
        try
        {
            using var reader = new StreamReader(stream);
            yaml.Load(reader);
        }
        catch (YamlException e)
        {
            throw new FormatException($"Invalid YAML at line {e.Start.Line}, column {e.Start.Column}: {e.Message}", e);
        }
        catch (ArgumentException e)
        {
            // YamlMappingNode rejects a key repeated in one map.
            throw new FormatException($"Invalid YAML: {e.Message}", e);
        }

        if (yaml.Documents.Count == 0)
        {
            return data;
        }
        if (yaml.Documents.Count > 1)
        {
            throw new FormatException("A settings file must contain a single YAML document.");
        }
        var root = yaml.Documents[0].RootNode;
        if (root is YamlScalarNode scalar && IsNull(scalar))
        {
            return data;
        }
        if (root is not YamlMappingNode map)
        {
            throw new FormatException($"The root of a settings file must be a map, not a {root.NodeType}.");
        }

        Visit(map, null, data);
        return data;
    }

    private static void Visit(YamlNode node, string? path, Dictionary<string, string?> data)
    {
        switch (node)
        {
            case YamlMappingNode map:
                if (map.Children.Count == 0 && path is not null)
                {
                    Set(data, path, null, node);
                }
                foreach (var (key, value) in map.Children)
                {
                    if (key is not YamlScalarNode { Value: { Length: > 0 } name })
                    {
                        throw new FormatException($"Line {key.Start.Line}: keys must be non-empty scalars.");
                    }
                    Visit(value, path is null ? name : ConfigurationPath.Combine(path, name), data);
                }
                break;
            case YamlSequenceNode sequence:
                if (sequence.Children.Count == 0 && path is not null)
                {
                    Set(data, path, null, node);
                }
                for (var i = 0; i < sequence.Children.Count; i++)
                {
                    Visit(sequence.Children[i], ConfigurationPath.Combine(path!, i.ToString(System.Globalization.CultureInfo.InvariantCulture)), data);
                }
                break;
            case YamlScalarNode scalar:
                Set(data, path!, IsNull(scalar) ? null : scalar.Value, node);
                break;
            default:
                throw new FormatException($"Line {node.Start.Line}: unsupported YAML node {node.NodeType}.");
        }
    }

    private static void Set(Dictionary<string, string?> data, string key, string? value, YamlNode node)
    {
        if (!data.TryAdd(key, value))
        {
            throw new FormatException($"Line {node.Start.Line}: the key '{key}' is set more than once (keys are case-insensitive).");
        }
    }

    private static bool IsNull(YamlScalarNode scalar) =>
        scalar.Style == ScalarStyle.Plain && scalar.Value is null or "" or "~" or "null" or "Null" or "NULL";
}
