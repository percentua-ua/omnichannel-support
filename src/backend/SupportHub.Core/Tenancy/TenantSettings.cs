using System.Buffers;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.Core.Tenancy;

/// <summary>
/// The tenants from the <c>Tenants</c> section. Each tenant carries all of its own settings under <c>Tenants:&lt;id&gt;</c>;
/// those sections are bound as named options per tenant (<see cref="TenantOptions"/>). Loaded before the container is
/// built, because the ids, databases and shop rules are needed to build it.
/// </summary>
public sealed partial class TenantSettings
{
    public const string SectionName = "Tenants";
    private const int MaxFileBytes = 16 * 1024;
    private const int MaxDescriptionLength = 300;
    private const int MaxDatabaseLength = 63;

    private static readonly HashSet<string> ReservedDatabases =
        new(["admin", "local", "config", MongoContext.SystemDatabase], StringComparer.OrdinalIgnoreCase);

    private static readonly SearchValues<char> InvalidDatabaseChars = SearchValues.Create("/\\. \"$*<>:|?");
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly Dictionary<string, TenantInfo> _byId;

    private TenantSettings(List<TenantInfo> tenants)
    {
        All = tenants;
        _byId = tenants.ToDictionary(t => t.Id, StringComparer.Ordinal);
    }

    /// <summary>No tenants: for build-time OpenAPI generation, which runs without configuration.</summary>
    public static TenantSettings None { get; } = new([]);

    public IReadOnlyList<TenantInfo> All { get; }

    /// <summary>Exact, case-sensitive match.</summary>
    public TenantInfo? Find(string id) => _byId.GetValueOrDefault(id);

    /// <summary>Reads the tenants; relative file paths resolve against <paramref name="contentRoot"/>.</summary>
    /// <exception cref="InvalidOperationException">Every problem found, in one message, without setting values.</exception>
    public static TenantSettings Load(IConfiguration configuration, string contentRoot)
    {
        var errors = new List<string>();
        var sections = configuration.GetSection(SectionName).GetChildren().ToList();
        if (sections.Count == 0)
        {
            errors.Add("No tenants configured (section Tenants)");
        }

        var tenants = new List<TenantInfo>();
        foreach (var section in sections)
        {
            var id = section.Key;
            var prefix = $"{SectionName}:{id}";
            if (id == "meta")
            {
                errors.Add($"Tenant id 'meta' is reserved ({prefix})");
            }
            else if (!TenantId().IsMatch(id))
            {
                errors.Add($"Tenant id '{id}' must be 2-32 characters of a-z, 0-9 and '-', starting with a letter");
            }

            var name = section["Name"]?.Trim() ?? "";
            if (name.Length == 0)
            {
                errors.Add($"{prefix}:Name is required");
            }
            var description = section["Description"]?.Trim() ?? "";
            if (description.Length > MaxDescriptionLength)
            {
                errors.Add($"{prefix}:Description is longer than {MaxDescriptionLength} characters");
            }
            var database = section["Mongo:Database"]?.Trim() ?? "";
            errors.AddRange(DatabaseErrors($"{prefix}:Mongo:Database", database));

            var iconFile = section["IconFile"];
            var icon = string.IsNullOrWhiteSpace(iconFile) ? null : ReadTextFile($"{prefix}:IconFile", iconFile, contentRoot, errors);
            if (icon is not null && !IsSvg(icon))
            {
                errors.Add($"{prefix}:IconFile '{iconFile}' is not an SVG image");
            }

            // Read and checked by PromptCatalog.
            var promptsFile = section["Assistant:PromptsFile"];
            tenants.Add(new TenantInfo(id, name, description, database, icon,
                string.IsNullOrWhiteSpace(promptsFile) ? null : Path.GetFullPath(promptsFile, contentRoot)));
        }

        errors.AddRange(Duplicates(tenants, t => t.Name, "Name"));
        errors.AddRange(Duplicates(tenants, t => t.Database, "Mongo:Database"));
        // Shared Meta webhooks are routed by these ids, so each may belong to one tenant only.
        errors.AddRange(Duplicates(tenants, t => configuration[$"{SectionName}:{t.Id}:Instagram:AccountId"], "Instagram:AccountId"));
        errors.AddRange(Duplicates(tenants, t => configuration[$"{SectionName}:{t.Id}:WhatsApp:PhoneNumberId"], "WhatsApp:PhoneNumberId"));

        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid tenant configuration:" + string.Concat(errors.Select(e => $"{Environment.NewLine}- {e}")));
        }
        return new TenantSettings(tenants);
    }

    private static IEnumerable<string> DatabaseErrors(string key, string database)
    {
        if (database.Length == 0)
        {
            yield return $"{key} is required";
            yield break;
        }
        if (ReservedDatabases.Contains(database))
        {
            yield return $"{key} '{database}' is reserved";
        }
        if (database.Length > MaxDatabaseLength)
        {
            yield return $"{key} is longer than {MaxDatabaseLength} characters";
        }
        if (database.AsSpan().ContainsAny(InvalidDatabaseChars))
        {
            yield return $"{key} '{database}' contains one of / \\ . \" $ * < > : | ? or a space";
        }
    }

    /// <summary>Names the tenants and the key, never the value.</summary>
    private static IEnumerable<string> Duplicates(List<TenantInfo> tenants, Func<TenantInfo, string?> value, string key) =>
        tenants.Where(t => !string.IsNullOrWhiteSpace(value(t)))
            .GroupBy(t => value(t)!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => $"Tenants {string.Join(" and ", group.Select(t => t.Id))} have the same {key}");

    /// <summary>A non-empty UTF-8 text file of at most 16 KB (the icon); null (with an error) otherwise.</summary>
    private static string? ReadTextFile(string key, string path, string contentRoot, List<string> errors)
    {
        var file = new FileInfo(Path.GetFullPath(path, contentRoot));
        var problem = !file.Exists ? "doesn't exist" : file.Length > MaxFileBytes ? "is larger than 16 KB" : null;
        string? text = null;
        if (problem is null)
        {
            try
            {
                text = StrictUtf8.GetString(File.ReadAllBytes(file.FullName)).TrimStart('﻿');
                problem = string.IsNullOrWhiteSpace(text) ? "is empty" : null;
            }
            catch (DecoderFallbackException)
            {
                problem = "isn't UTF-8 text";
            }
        }
        if (problem is not null)
        {
            errors.Add($"{key} '{path}' {problem}");
        }
        return problem is null ? text : null;
    }

    /// <summary>Starts, after an optional XML declaration and whitespace, with an <c>&lt;svg</c> element.</summary>
    private static bool IsSvg(string text)
    {
        var rest = text.TrimStart();
        if (rest.StartsWith("<?xml", StringComparison.Ordinal))
        {
            var end = rest.IndexOf("?>", StringComparison.Ordinal);
            rest = end < 0 ? "" : rest[(end + 2)..].TrimStart();
        }
        return rest.StartsWith("<svg", StringComparison.Ordinal) && rest.Length > 4 && (char.IsWhiteSpace(rest[4]) || rest[4] is '>' or '/');
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{1,31}$")]
    private static partial Regex TenantId();
}
