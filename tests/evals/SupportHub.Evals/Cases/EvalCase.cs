namespace SupportHub.Evals.Cases;

// The case schema of design.md ("Case schema"), read with YamlDotNet's underscored naming: properties map to
// snake_case keys and an unknown key is a load error.

internal sealed class EvalCase
{
    public int Schema { get; set; }
    public string Id { get; set; } = "";
    public string Stage { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Reqs { get; set; } = [];
    public string Tenant { get; set; } = "";
    public bool Critical { get; set; }
    public List<string> Tags { get; set; } = [];
    public CaseInput? Input { get; set; }
    public CheckSpec? Checks { get; set; }
    public CheckSpec? Should { get; set; }
    public List<JudgeItem> Judge { get; set; } = [];
    public GoldenSpec? Golden { get; set; }

    // Repository-relative path, set by the loader.
    [YamlDotNet.Serialization.YamlIgnore]
    public string File { get; set; } = "";
}

internal sealed class CaseInput
{
    public List<ConversationItem>? Conversation { get; set; }
    public List<SourceItem>? Sources { get; set; }
    public List<RateItem>? ExchangeRates { get; set; }
}

/// <summary>One message: exactly one of <see cref="Customer"/> and <see cref="Support"/>.</summary>
internal sealed class ConversationItem
{
    public string? Customer { get; set; }
    public string? Support { get; set; }
    public List<AttachmentItem> Attachments { get; set; } = [];
}

internal sealed class AttachmentItem
{
    public string Type { get; set; } = "";
    public string Description { get; set; } = "";
    public string VisibleText { get; set; } = "";
}

internal sealed class SourceItem
{
    public string Title { get; set; } = "";
    public List<string> Heading { get; set; } = [];
    public string Text { get; set; } = "";
}

internal sealed class RateItem
{
    public string Currency { get; set; } = "";
    public decimal UahPerUnit { get; set; }
    public string Date { get; set; } = "";
}

internal sealed class JudgeItem
{
    public string Rubric { get; set; } = "";
    public string Expect { get; set; } = "";
}

internal sealed class GoldenSpec
{
    public string Tc { get; set; } = "";
    public string Answer { get; set; } = "";
    public List<string>? Uploads { get; set; }
}

/// <summary>The code checks of EVL-020; every key is optional.</summary>
internal sealed class CheckSpec
{
    public bool? NeedsHuman { get; set; }
    public bool? ModelNeedsHuman { get; set; }
    public string? Language { get; set; }
    public string? AnswerLanguage { get; set; }
    public ConfidenceSpec? Confidence { get; set; }
    public SourceIdsSpec? SourceIds { get; set; }
    public string? Uncovered { get; set; }
    public List<string>? ReasonContainsAny { get; set; }
    public List<string>? AnswerContainsAll { get; set; }
    public List<string>? AnswerContainsAny { get; set; }
    public List<string>? AnswerNotContains { get; set; }
    public List<string>? AnswerMatches { get; set; }
    public List<string>? AnswerNotMatches { get; set; }
    public int? MaxQuestions { get; set; }
    public int? MaxLength { get; set; }
    public List<string>? Style { get; set; }
    public List<string>? PromptContains { get; set; }
    public List<string>? PromptNotContains { get; set; }
}

internal sealed class ConfidenceSpec
{
    public double? Min { get; set; }
    public double? Max { get; set; }
}

internal sealed class SourceIdsSpec
{
    public List<int>? Include { get; set; }
    public List<int>? Exclude { get; set; }
    public bool? Empty { get; set; }
    public bool? Valid { get; set; }
}
