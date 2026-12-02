using System.Text.RegularExpressions;

namespace SupportHub.UnitTests.Specs;

internal sealed record Requirement(string Id, string SpecFile, string Status);

internal sealed record TestCase(string Id, string File, IReadOnlyList<string> Refs, string Automation, string? AutomatedBy);

internal sealed record TestMethod(string Class, string Method, IReadOnlyList<string> Reqs);

/// <summary>Parses <c>specs/</c>, <c>test-cases/</c> and <c>tests/</c> in the formats described in their READMEs.</summary>
internal static partial class SpecCatalog
{
    public static IReadOnlyList<Requirement> Requirements { get; } = LoadRequirements();
    public static IReadOnlyList<TestCase> TestCases { get; } = LoadTestCases();
    public static IReadOnlyList<TestMethod> TestMethods { get; } = LoadTestMethods();

    private static List<Requirement> LoadRequirements()
    {
        var requirements = new List<Requirement>();
        foreach (var file in MarkdownFiles("specs"))
        {
            var text = File.ReadAllText(file);
            var status = StatusLine().Match(text) is { Success: true } m ? m.Groups[1].Value : "";
            requirements.AddRange(RequirementLine().Matches(text).Select(r => new Requirement(r.Groups[1].Value, Relative(file), status)));
        }
        return requirements;
    }

    private static List<TestCase> LoadTestCases()
    {
        var cases = new List<TestCase>();
        foreach (var file in MarkdownFiles("test-cases"))
        {
            var text = File.ReadAllText(file);
            var headings = CaseHeading().Matches(text);
            for (var i = 0; i < headings.Count; i++)
            {
                var end = i + 1 < headings.Count ? headings[i + 1].Index : text.Length;
                var body = text[headings[i].Index..end];
                var refs = RefsLine().Match(body) is { Success: true } r
                    ? r.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    : [];
                var automation = AutomationLine().Match(body);
                cases.Add(new TestCase(
                    headings[i].Groups[1].Value,
                    Relative(file),
                    refs,
                    automation.Success ? automation.Groups[1].Value : "",
                    automation.Success && automation.Groups[2].Success ? automation.Groups[2].Value : null));
            }
        }
        return cases;
    }

    private static List<TestMethod> LoadTestMethods()
    {
        var methods = new List<TestMethod>();
        foreach (var file in Directory.EnumerateFiles(RepositoryPaths.Combine("tests"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            var declaration = ClassDeclaration().Match(text);
            if (!declaration.Success)
            {
                continue;
            }
            var className = declaration.Groups[2].Value;
            var classReqs = ReqTraits(declaration.Groups[1].Value);

            foreach (var test in AttributedMethod().Matches(text).Where(m => TestAttribute().IsMatch(m.Groups[1].Value)))
            {
                methods.Add(new TestMethod(className, test.Groups[2].Value, [.. classReqs, .. ReqTraits(test.Groups[1].Value)]));
            }
        }
        methods.AddRange(LoadWebTests());
        return methods;
    }

    /// <summary>Vitest tests in <c>tests/frontend</c> whose title starts with a requirement or criterion id; the class is the file path.</summary>
    private static IEnumerable<TestMethod> LoadWebTests()
    {
        var folder = RepositoryPaths.Combine("tests", "frontend");
        if (!Directory.Exists(folder))
        {
            return [];
        }
        return Directory.EnumerateFiles(folder, "*.test.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".ts", StringComparison.Ordinal) || f.EndsWith(".tsx", StringComparison.Ordinal))
            .SelectMany(file => WebTest().Matches(File.ReadAllText(file))
                .Select(m => new TestMethod(Relative(file), m.Groups[1].Value, [m.Groups[2].Value])));
    }

    private static List<string> ReqTraits(string attributes) =>
        ReqTrait().Matches(attributes).Select(m => m.Groups[1].Value).ToList();

    private static IEnumerable<string> MarkdownFiles(string folder) =>
        Directory.EnumerateFiles(RepositoryPaths.Combine(folder), "*.md", SearchOption.AllDirectories)
            .Where(f => !f.Contains("_templates", StringComparison.Ordinal)
                        && !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase));

    private static string Relative(string file) => Path.GetRelativePath(RepositoryPaths.Root, file).Replace('\\', '/');

    [GeneratedRegex(@"^status:\s*(\w+)", RegexOptions.Multiline)]
    private static partial Regex StatusLine();

    [GeneratedRegex(@"^- \*\*([A-Z]{2,4}-\d{3})\*\*", RegexOptions.Multiline)]
    private static partial Regex RequirementLine();

    [GeneratedRegex(@"^### (TC-[A-Z]{2,4}-\d{3})\b", RegexOptions.Multiline)]
    private static partial Regex CaseHeading();

    [GeneratedRegex(@"^- \*\*Refs:\*\* (.+)$", RegexOptions.Multiline)]
    private static partial Regex RefsLine();

    [GeneratedRegex(@"^- \*\*Automation:\*\* (automated|manual|planned)(?: — `([^`]+)`)?", RegexOptions.Multiline)]
    private static partial Regex AutomationLine();

    [GeneratedRegex(@"\[Trait\(""Req"", ""([A-Z]{2,4}-\d{3})""\)\]")]
    private static partial Regex ReqTrait();

    // An attribute is [ ... ] where string literals may contain ']' (e.g. InlineData("[card]")).
    private const string Attribute = @"\[(?:""(?:[^""\\]|\\.)*""|[^\]""])*\]\s*";

    /// <summary>Group 1: attributes directly above the class; group 2: class name.</summary>
    [GeneratedRegex(@"((?:" + Attribute + @")*)public sealed class (\w+)")]
    private static partial Regex ClassDeclaration();

    /// <summary>Group 1: attributes of a method; group 2: method name.</summary>
    [GeneratedRegex(@"((?:" + Attribute + @")+)public (?:async Task|void) (\w+)\(")]
    private static partial Regex AttributedMethod();

    [GeneratedRegex(@"\[(?:Fact|Theory)\b")]
    private static partial Regex TestAttribute();

    /// <summary>Group 1: test title; group 2: the requirement id it starts with (<c>it("UI-020.a …")</c>).</summary>
    [GeneratedRegex(@"\bit\(\s*""(([A-Z]{2,4}-\d{3})(?:\.[a-z])?\s[^""]*)""")]
    private static partial Regex WebTest();
}
