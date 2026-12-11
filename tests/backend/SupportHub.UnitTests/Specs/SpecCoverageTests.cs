namespace SupportHub.UnitTests.Specs;

/// <summary>Keeps specs, test cases and tests linked (see <c>test-cases/README.md</c>).</summary>
public sealed class SpecCoverageTests
{
    private static readonly HashSet<string> RequirementIds = SpecCatalog.Requirements.Select(r => r.Id).ToHashSet();

    [Fact]
    public void Catalog_is_parsed()
    {
        Assert.NotEmpty(SpecCatalog.Requirements);
        Assert.NotEmpty(SpecCatalog.TestCases);
        Assert.Contains(SpecCatalog.TestMethods, m => m.Method == nameof(Catalog_is_parsed));
    }

    [Fact]
    public void Requirement_ids_are_unique()
    {
        var duplicates = SpecCatalog.Requirements.GroupBy(r => r.Id).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} in {string.Join(", ", g.Select(r => r.SpecFile))}");

        Assert.Empty(duplicates);
    }

    [Fact]
    public void Test_case_ids_are_unique()
    {
        var duplicates = SpecCatalog.TestCases.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => g.Key);

        Assert.Empty(duplicates);
    }

    [Fact]
    public void Test_traits_reference_existing_requirements()
    {
        var unknown = SpecCatalog.TestMethods
            .SelectMany(m => m.Reqs.Where(r => !RequirementIds.Contains(r)).Select(r => $"{m.Class}.{m.Method} → {r}"));

        Assert.Empty(unknown);
    }

    [Fact]
    public void Test_cases_reference_existing_requirements()
    {
        var invalid = SpecCatalog.TestCases
            .SelectMany(c => c.Refs.Count == 0
                ? [$"{c.Id} has no Refs"]
                : c.Refs.Where(r => !RequirementIds.Contains(r)).Select(r => $"{c.Id} → {r}"));

        Assert.Empty(invalid);
    }

    [Fact]
    public void Automated_test_cases_name_existing_tests()
    {
        var tests = SpecCatalog.TestMethods.Select(m => $"{m.Class}.{m.Method}").ToHashSet();
        // Web cases name a test file; it must contain a test for one of the case's requirements.
        bool WebFileCovers(TestCase c) =>
            SpecCatalog.TestMethods.Any(m => m.Class == c.AutomatedBy && m.Reqs.Intersect(c.Refs).Any());
        var invalid = SpecCatalog.TestCases
            .Where(c => c.Automation.Length == 0
                        || (c.Automation == "automated"
                            && (c.AutomatedBy is null || !(tests.Contains(c.AutomatedBy) || WebFileCovers(c)))))
            .Select(c => $"{c.Id} ({c.File}): automation '{c.Automation}' → {c.AutomatedBy ?? "no test named"}");

        Assert.Empty(invalid);
    }

    [Fact]
    public void Every_implemented_requirement_is_covered()
    {
        var covered = SpecCatalog.TestMethods.SelectMany(m => m.Reqs)
            .Concat(SpecCatalog.TestCases.SelectMany(c => c.Refs))
            .Concat(SpecCatalog.EvalCases.SelectMany(c => c.Reqs))
            .ToHashSet();
        var uncovered = SpecCatalog.Requirements
            .Where(r => r.Status == "implemented" && !covered.Contains(r.Id))
            .Select(r => $"{r.Id} ({r.SpecFile})");

        Assert.Empty(uncovered);
    }

    [Fact]
    [Trait("Req", "EVL-013")]
    public void Eval_cases_have_unique_ids_equal_to_their_file_names_and_existing_refs()
    {
        Assert.NotEmpty(SpecCatalog.EvalCases);
        Assert.Empty(SpecCatalog.EvalCaseProblems(SpecCatalog.EvalCases, RequirementIds));
    }

    [Fact]
    [Trait("Req", "EVL-013")]
    public void An_unknown_ref_or_a_duplicate_eval_case_id_is_named()
    {
        var folder = Directory.CreateTempSubdirectory("supporthub-eval-cases-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "draft"));
            Directory.CreateDirectory(Path.Combine(folder, "golden"));
            File.WriteAllText(Path.Combine(folder, "draft", "case-a.yaml"), "schema: 1\nid: case-a\nreqs: [AST-001, AST-999]\n");
            File.WriteAllText(Path.Combine(folder, "golden", "case-a.yaml"), "schema: 1\nid: case-a\nreqs: [AST-001]\n");

            var problems = SpecCatalog.EvalCaseProblems(SpecCatalog.LoadEvalCases(folder), RequirementIds);

            Assert.Contains(problems, p => p.Contains("draft/case-a.yaml → AST-999", StringComparison.Ordinal));
            Assert.Contains(problems, p => p.StartsWith("Eval case id 'case-a' is used by", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    [Trait("Req", "EVL-016")]
    public void Golden_case_files_match_the_golden_answers()
    {
        Assert.NotEmpty(SpecCatalog.GoldenAnswers);
        Assert.Empty(SpecCatalog.GoldenProblems(SpecCatalog.EvalCases, SpecCatalog.GoldenAnswers));
    }

    [Fact]
    [Trait("Req", "EVL-016")]
    public void A_changed_unknown_duplicate_or_missing_golden_case_is_named()
    {
        var answer = SpecCatalog.GoldenAnswers["TC-GLD-001"];
        var changed = new EvalCaseFile("golden/gld-001.yaml", "gld-001", ["AST-001"], "TC-GLD-001", answer.Replace("80", "90", StringComparison.Ordinal));
        var unknown = new EvalCaseFile("golden/gld-999.yaml", "gld-999", ["AST-001"], "TC-GLD-999", "Invented.");
        var first = new EvalCaseFile("golden/gld-001-a.yaml", "gld-001-a", ["AST-001"], "TC-GLD-001", answer);
        var second = first with { File = "golden/gld-001-b.yaml", Id = "gld-001-b" };
        var withNewCase = new Dictionary<string, string>
        {
            ["TC-GLD-001"] = answer,
            ["TC-GLD-106"] = "Invented golden answer."
        };

        Assert.Contains("golden/gld-001.yaml: golden.answer differs from the TC-GLD-001 golden answer in golden.md",
            SpecCatalog.GoldenProblems([changed], withNewCase));
        Assert.Contains(SpecCatalog.GoldenProblems([unknown], withNewCase), p => p.Contains("TC-GLD-999 is not a TC-GLD case", StringComparison.Ordinal));
        Assert.Contains(SpecCatalog.GoldenProblems([first, second], withNewCase), p => p.StartsWith("TC-GLD-001 has more than one case file", StringComparison.Ordinal));
        Assert.Contains(SpecCatalog.GoldenProblems([first], withNewCase), p => p.StartsWith("TC-GLD-106 has a golden answer", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Req", "EVL-016")]
    public void A_golden_answer_is_the_text_between_the_first_and_the_last_quote()
    {
        var answers = SpecCatalog.ParseGoldenAnswers(
            "### TC-GLD-102 — Invented\n**Golden answer:** \"Yes — tick \"Gift wrap\" at checkout.\"\n\n### TC-GLD-103 — No answer yet\n");

        Assert.Equal("Yes — tick \"Gift wrap\" at checkout.", Assert.Single(answers).Value);
    }
}
