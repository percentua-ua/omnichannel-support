using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace SupportHub.Evals.Grading;

/// <summary><c>test-cases/eval-cases/judge-rubric.yaml</c>: the shared criteria the judge grades against (EVL-060, EVL-066).</summary>
internal sealed class JudgeRubric
{
    public const string FileName = "judge-rubric.yaml";
    public const string MatchesGolden = "matches_golden";

    private static readonly IDeserializer Yaml = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .Build();

    public int Schema { get; set; }
    public List<RubricCriterion> Criteria { get; set; } = [];

    public RubricCriterion? Find(string id) => Criteria.FirstOrDefault(c => c.Id == id);

    /// <returns>The rubric, or null with the problems added to <paramref name="errors"/>.</returns>
    public static JudgeRubric? Load(string path, List<string> errors)
    {
        if (!File.Exists(path))
        {
            errors.Add($"The judge rubric {path} doesn't exist");
            return null;
        }
        JudgeRubric? rubric;
        try
        {
            rubric = Yaml.Deserialize<JudgeRubric?>(File.ReadAllText(path));
        }
        catch (YamlException ex)
        {
            errors.Add($"{FileName}: {ex.Message}{(ex.InnerException is null ? "" : $" {ex.InnerException.Message}")}");
            return null;
        }
        var problems = new List<string>();
        if (rubric is null || rubric.Schema != 1)
        {
            problems.Add("schema must be 1");
        }
        foreach (var criterion in rubric?.Criteria ?? [])
        {
            if (string.IsNullOrWhiteSpace(criterion.Id) || string.IsNullOrWhiteSpace(criterion.Question)
                || string.IsNullOrWhiteSpace(criterion.PassIf) || string.IsNullOrWhiteSpace(criterion.FailIf))
            {
                problems.Add($"criterion '{criterion.Id}' needs an id, a question, pass_if and fail_if");
            }
        }
        problems.AddRange((rubric?.Criteria ?? []).GroupBy(c => c.Id, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .Select(g => $"criterion '{g.Key}' is defined more than once"));
        if (rubric is { Criteria.Count: 0 })
        {
            problems.Add("criteria is empty");
        }
        errors.AddRange(problems.Select(p => $"{FileName}: {p}"));
        return problems.Count == 0 ? rubric : null;
    }
}
