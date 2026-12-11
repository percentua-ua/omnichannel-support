using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SupportHub.UnitTests.Evals;

/// <summary>Tells judge calls from draft calls in a <see cref="FakeAnthropicHandler"/> and builds the judge's replies.</summary>
internal static partial class FakeJudge
{
    public const string Model = "claude-haiku-5-5";

    public static bool IsJudgeCall(string body) => (string?)JsonNode.Parse(body)!["model"] == Model;

    public static string User(string body) => (string)JsonNode.Parse(body)!["messages"]![0]!["content"]!;

    public static string System(string body) => string.Join("\n", JsonNode.Parse(body)!["system"]!.AsArray().Select(b => (string?)b!["text"]));

    /// <summary>The criterion ids the judge was asked to grade.</summary>
    public static List<string> Criteria(string body) => CriterionTag().Matches(User(body)).Select(m => m.Groups[1].Value).ToList();

    /// <summary>The draft answer the judge was given.</summary>
    public static string Answer(string body) => AnswerBlock().Match(User(body)).Groups[1].Value;

    /// <summary>A judge reply with <paramref name="verdict"/> (and the evidence "Evidence for &lt;criterion&gt;.") for every criterion asked.</summary>
    public static FakeReply Reply(string body, Func<string, string> verdict) =>
        new(JsonSerializer.Serialize(new
        {
            verdicts = Criteria(body).Select(c => new { criterion = c, verdict = verdict(c), evidence = $"Evidence for {c}." })
        }));

    /// <summary>Draft calls get <paramref name="draft"/>, judge calls <paramref name="verdict"/> per criterion.</summary>
    public static FakeAnthropicHandler Handler(Func<string, string> verdict, Func<int, string, FakeReply>? draft = null) =>
        new((call, body) => IsJudgeCall(body) ? Reply(body, verdict) : draft?.Invoke(call, body) ?? new FakeReply(FakeReply.Draft()));

    [GeneratedRegex("<criterion id=\"([a-z_]+)\">")]
    private static partial Regex CriterionTag();

    [GeneratedRegex("<answer>\n(.*?)\n</answer>", RegexOptions.Singleline)]
    private static partial Regex AnswerBlock();
}
