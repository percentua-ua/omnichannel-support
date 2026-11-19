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
            .ToHashSet();
        var uncovered = SpecCatalog.Requirements
            .Where(r => r.Status == "implemented" && !covered.Contains(r.Id))
            .Select(r => $"{r.Id} ({r.SpecFile})");

        Assert.Empty(uncovered);
    }
}
