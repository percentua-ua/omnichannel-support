using System.Globalization;
using System.Text.RegularExpressions;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;

namespace SupportHub.Evals;

/// <summary>The <c>Evals</c> section of <c>appsettings.yaml</c>: defaults of the command-line options.</summary>
internal sealed class EvalSettings
{
    public const string SectionName = "Evals";

    public int Runs { get; set; } = 3;
    public int Parallelism { get; set; } = 4;
    public double Tolerance { get; set; } = 0.34;
    public double MaxCostUsd { get; set; } = 5.00;

    // EVL-003: whose key in the API's user secrets to use when Anthropic:ApiKey isn't set; --key-tenant overrides it.
    public string? KeyTenant { get; set; }

    public string JudgeModel { get; set; } = "claude-haiku-5-5";
    public int JudgeMaxTokens { get; set; } = 8000;
    public int SampleForReview { get; set; } = 10;
    public CalibrationSettings Calibration { get; set; } = new();
}

/// <summary>The command line (spec: Interfaces). Unknown options and out-of-range values are errors (exit code 2).</summary>
internal sealed partial record EvalOptions
{
    public const int MaxRuns = 10;

    public string Stage { get; init; } = EvalCaseLoader.DraftStage;
    public string? Cases { get; init; }
    public string? Tag { get; init; }
    public int Runs { get; init; }
    public int Parallel { get; init; }
    public string? PromptsFile { get; init; }
    public string? Model { get; init; }
    public string? FastModel { get; init; }
    public string Label { get; init; } = "";
    public string? BaselineFile { get; init; }
    public bool UpdateBaseline { get; init; }
    public double Tolerance { get; init; }
    public double MaxCostUsd { get; init; }
    public bool DryRun { get; init; }
    public string? KeyTenant { get; init; }
    public bool Judge { get; init; }
    // Null: Evals:SampleForReview.
    public int? SampleForReview { get; init; }
    public string? ImportLabels { get; init; }
    public string? SignOff { get; init; }
    public bool Calibrate { get; init; }
    public bool Archive { get; init; }

    public bool IsSubset => Cases is not null || Tag is not null;

    public bool IsVariant => PromptsFile is not null || Model is not null || FastModel is not null;

    public static EvalOptions Parse(IReadOnlyList<string> args, EvalSettings defaults, List<string> errors)
    {
        var options = new EvalOptions
        {
            Runs = defaults.Runs,
            Parallel = defaults.Parallelism,
            Tolerance = defaults.Tolerance,
            MaxCostUsd = defaults.MaxCostUsd
        };
        for (var i = 0; i < args.Count; i++)
        {
            var name = args[i];
            if (FlagOptions.TryGetValue(name, out var flag))
            {
                options = flag(options);
                continue;
            }
            var hasValue = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal);
            if (!ValueOptions.TryGetValue(name, out var set))
            {
                // An unknown option's value is skipped, so it isn't reported as a second unknown option.
                errors.Add($"Unknown option {name}");
                i += hasValue ? 1 : 0;
            }
            else if (!hasValue)
            {
                errors.Add($"{name} needs a value");
            }
            else
            {
                options = set(options, args[++i], errors);
            }
        }

        (bool Failed, string Message)[] rules =
        [
            (options.Runs is < 1 or > MaxRuns, $"--runs must be between 1 and {MaxRuns}"),
            (options.Parallel < 1, "--parallel must be at least 1"),
            (options.Tolerance is not (>= 0 and <= 1), "--tolerance must be between 0 and 1"),
            (!double.IsFinite(options.MaxCostUsd) || options.MaxCostUsd <= 0, "--max-cost-usd must be a number above 0"),
            (options.Stage != EvalCaseLoader.DraftStage, EvalCaseLoader.Stages.Contains(options.Stage)
                ? $"--stage {options.Stage} is not available yet; this version runs the draft stage"
                : $"--stage must be one of {string.Join(", ", EvalCaseLoader.Stages)}"),
            (options.SampleForReview < 0, "--sample-for-review must be 0 or more"),
            (options.SampleForReview is not null && !options.Judge, "--sample-for-review needs --judge"),
            (options.ImportLabels is not null && (options.Judge || options.Calibrate || options.UpdateBaseline || options.DryRun),
                "--import-labels runs alone: it can't be combined with --judge, --calibrate, --update-baseline or --dry-run"),
            (options.Calibrate && (options.Judge || options.UpdateBaseline), "--calibrate can't be combined with --judge or --update-baseline"),
            (options.SignOff is not null && (options.Judge || options.Calibrate || options.UpdateBaseline || options.DryRun || options.ImportLabels is not null),
                "--sign-off runs alone: it can't be combined with --judge, --calibrate, --update-baseline, --dry-run or --import-labels"),
            // EVL-036: only a run that made its calls has a summary.md to archive.
            (options.Archive && (options.DryRun || options.ImportLabels is not null || options.Calibrate),
                "--archive can't be combined with --dry-run, --import-labels or --calibrate"),
            (options.Label.Length > 0 && !LabelPattern().IsMatch(options.Label), "--label may only use letters, digits, '.', '_' and '-' (at most 40)")
        ];
        errors.AddRange(rules.Where(r => r.Failed).Select(r => r.Message));
        return options;
    }

    private static readonly Dictionary<string, Func<EvalOptions, EvalOptions>> FlagOptions = new(StringComparer.Ordinal)
    {
        ["--dry-run"] = o => o with { DryRun = true },
        ["--update-baseline"] = o => o with { UpdateBaseline = true },
        ["--judge"] = o => o with { Judge = true },
        ["--calibrate"] = o => o with { Calibrate = true },
        ["--archive"] = o => o with { Archive = true }
    };

    private static readonly Dictionary<string, Func<EvalOptions, string, List<string>, EvalOptions>> ValueOptions = new(StringComparer.Ordinal)
    {
        ["--stage"] = (o, v, _) => o with { Stage = v },
        ["--cases"] = (o, v, _) => o with { Cases = v },
        ["--tag"] = (o, v, _) => o with { Tag = v },
        ["--runs"] = (o, v, e) => o with { Runs = Int("--runs", v, e) },
        ["--parallel"] = (o, v, e) => o with { Parallel = Int("--parallel", v, e) },
        ["--prompts"] = (o, v, _) => o with { PromptsFile = v },
        ["--model"] = (o, v, _) => o with { Model = v },
        ["--fast-model"] = (o, v, _) => o with { FastModel = v },
        ["--label"] = (o, v, _) => o with { Label = v },
        ["--baseline"] = (o, v, _) => o with { BaselineFile = v },
        ["--tolerance"] = (o, v, e) => o with { Tolerance = Number("--tolerance", v, e) },
        ["--max-cost-usd"] = (o, v, e) => o with { MaxCostUsd = Number("--max-cost-usd", v, e) },
        ["--key-tenant"] = (o, v, _) => o with { KeyTenant = v },
        ["--sample-for-review"] = (o, v, e) => o with { SampleForReview = Int("--sample-for-review", v, e) },
        ["--import-labels"] = (o, v, _) => o with { ImportLabels = v },
        ["--sign-off"] = (o, v, _) => o with { SignOff = v }
    };

    private static int Int(string name, string value, List<string> errors)
    {
        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }
        errors.Add($"{name} '{value}' is not a whole number");
        return 0;
    }

    private static double Number(string name, string value, List<string> errors)
    {
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }
        errors.Add($"{name} '{value}' is not a number");
        return 0;
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,40}$")]
    private static partial Regex LabelPattern();
}
