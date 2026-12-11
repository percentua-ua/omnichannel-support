using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SupportHub.UnitTests.Specs;

internal sealed record Requirement(string Id, string SpecFile, string Status);

internal sealed record TestCase(string Id, string File, IReadOnlyList<string> Refs, string Automation, string? AutomatedBy);

internal sealed record TestMethod(string Class, string Method, IReadOnlyList<string> Reqs);

/// <param name="GoldenTc">The TC-GLD id of a golden case (EVL-015); null for other cases.</param>
internal sealed record EvalCaseFile(string File, string Id, IReadOnlyList<string> Reqs, string? GoldenTc, string? GoldenAnswer);

/// <summary>Parses <c>specs/</c>, <c>test-cases/</c> and <c>tests/</c> in the formats described in their READMEs.</summary>
internal static partial class SpecCatalog
{
    // Before the properties below: static initializers run in order.
    private static readonly IDeserializer Yaml = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    public static IReadOnlyList<Requirement> Requirements { get; } = LoadRequirements();
    public static IReadOnlyList<TestCase> TestCases { get; } = LoadTestCases();
    public static IReadOnlyList<TestMethod> TestMethods { get; } = LoadTestMethods();
    public static IReadOnlyList<EvalCaseFile> EvalCases { get; } = LoadEvalCases(RepositoryPaths.Combine("test-cases", "eval-cases"));
    public static IReadOnlyDictionary<string, string> GoldenAnswers { get; } =
        ParseGoldenAnswers(File.ReadAllText(RepositoryPaths.Combine("test-cases", "suites", "golden.md")));

    /// <summary>
    /// The eval case files in the stage folders below <paramref name="folder"/> (EVL-013): <c>id</c> and the one-line
    /// <c>reqs</c> list by regex, <c>golden.tc</c> and <c>golden.answer</c> (a block scalar) with a YAML parser.
    /// </summary>
    public static List<EvalCaseFile> LoadEvalCases(string folder) =>
        Directory.EnumerateDirectories(folder)
            .SelectMany(stage => Directory.EnumerateFiles(stage, "*.yaml"))
            .Order(StringComparer.Ordinal)
            .Select(file =>
            {
                var text = File.ReadAllText(file);
                var reqs = EvalReqsLine().Match(text) is { Success: true } r
                    ? r.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    : [];
                var golden = Yaml.Deserialize<GoldenYaml?>(text)?.Golden;
                return new EvalCaseFile(Relative(file), EvalIdLine().Match(text).Groups[1].Value, reqs, golden?.Tc, golden?.Answer);
            })
            .ToList();

    /// <summary>Per <c>### TC-GLD-NNN</c>: the text between the first and the last <c>"</c> of its <c>**Golden answer:**</c> line (EVL-016).</summary>
    public static Dictionary<string, string> ParseGoldenAnswers(string markdown)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        var headings = GoldenHeading().Matches(markdown);
        for (var i = 0; i < headings.Count; i++)
        {
            var end = i + 1 < headings.Count ? headings[i + 1].Index : markdown.Length;
            var line = GoldenAnswerLine().Match(markdown[headings[i].Index..end]);
            var text = line.Groups[1].Value;
            if (line.Success && text.IndexOf('"', StringComparison.Ordinal) is var first and >= 0 && text.LastIndexOf('"') is var last && last > first)
            {
                answers[headings[i].Groups[1].Value] = text[(first + 1)..last];
            }
        }
        return answers;
    }

    /// <summary>EVL-013: unique ids equal to the file names, and existing requirement ids in <c>reqs</c>.</summary>
    public static List<string> EvalCaseProblems(IReadOnlyList<EvalCaseFile> cases, IReadOnlySet<string> requirementIds)
    {
        var problems = new List<string>();
        foreach (var evalCase in cases)
        {
            if (evalCase.Id != Path.GetFileNameWithoutExtension(evalCase.File))
            {
                problems.Add($"{evalCase.File}: id '{evalCase.Id}' differs from the file name");
            }
            problems.AddRange(evalCase.Reqs.Count == 0
                ? [$"{evalCase.File} has no reqs"]
                : evalCase.Reqs.Where(r => !requirementIds.Contains(r)).Select(r => $"{evalCase.File} → {r}"));
        }
        problems.AddRange(cases.GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => $"Eval case id '{g.Key}' is used by {string.Join(", ", g.Select(c => c.File))}"));
        return problems;
    }

    /// <summary>EVL-016: golden case files and the golden answers in <c>golden.md</c> stay in step.</summary>
    public static List<string> GoldenProblems(IReadOnlyList<EvalCaseFile> cases, IReadOnlyDictionary<string, string> goldenAnswers)
    {
        var golden = cases.Where(c => c.GoldenTc is not null).ToList();
        var problems = new List<string>();
        foreach (var evalCase in golden)
        {
            if (!goldenAnswers.TryGetValue(evalCase.GoldenTc!, out var answer))
            {
                problems.Add($"{evalCase.File}: {evalCase.GoldenTc} is not a TC-GLD case with a golden answer in golden.md");
            }
            else if (!string.Equals(evalCase.GoldenAnswer, answer, StringComparison.Ordinal))
            {
                problems.Add($"{evalCase.File}: golden.answer differs from the {evalCase.GoldenTc} golden answer in golden.md");
            }
        }
        problems.AddRange(golden.GroupBy(c => c.GoldenTc!, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} has more than one case file: {string.Join(", ", g.Select(c => c.File))}"));
        problems.AddRange(goldenAnswers.Keys.Where(tc => golden.All(c => c.GoldenTc != tc))
            .Select(tc => $"{tc} has a golden answer in golden.md but no case file in test-cases/eval-cases/golden/"));
        return problems;
    }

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

    [GeneratedRegex(@"^id:\s*(\S+)", RegexOptions.Multiline)]
    private static partial Regex EvalIdLine();

    [GeneratedRegex(@"^reqs: \[(.*)\]", RegexOptions.Multiline)]
    private static partial Regex EvalReqsLine();

    [GeneratedRegex(@"^### (TC-GLD-\d{3})\b", RegexOptions.Multiline)]
    private static partial Regex GoldenHeading();

    [GeneratedRegex(@"^\*\*Golden answer:\*\* (.+)$", RegexOptions.Multiline)]
    private static partial Regex GoldenAnswerLine();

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

    private sealed class GoldenYaml
    {
        public GoldenSection? Golden { get; set; }
    }

    private sealed class GoldenSection
    {
        public string? Tc { get; set; }
        public string? Answer { get; set; }
    }
}
