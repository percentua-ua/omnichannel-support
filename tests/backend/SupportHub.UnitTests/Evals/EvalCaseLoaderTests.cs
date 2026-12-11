using System.Text.RegularExpressions;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Knowledge;
using SupportHub.Evals;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Running;

namespace SupportHub.UnitTests.Evals;

public sealed class EvalCaseLoaderTests : IDisposable
{
    private static readonly string CasesRoot = RepositoryPaths.Combine("test-cases", "eval-cases");
    private static readonly string[] KnowledgeFolders = ["knowledge", "manual-upload"];
    private readonly EvalFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    [Trait("Req", "EVL-010")]
    [Trait("Req", "EVL-015")]
    public void Every_committed_case_loads()
    {
        var result = EvalCaseLoader.LoadAll(CasesRoot, RepositoryPaths.Root);

        Assert.Empty(result.Errors);
        Assert.Equal(20, result.Cases.Count(c => c.File.StartsWith("test-cases/eval-cases/draft/", StringComparison.Ordinal)));
        Assert.Equal(11, result.Cases.Count(c => c.File.StartsWith("test-cases/eval-cases/golden/", StringComparison.Ordinal)));
    }

    [Fact]
    [Trait("Req", "EVL-010")]
    public void A_case_loads_with_its_id_stage_and_requirements()
    {
        var evalCase = LoadReal("draft", "draft-en-customer-uk-sources");

        Assert.Equal("draft-en-customer-uk-sources", evalCase.Id);
        Assert.Equal("draft", evalCase.Stage);
        Assert.Equal(["AST-020", "AST-001"], evalCase.Reqs);
    }

    [Fact]
    [Trait("Req", "EVL-010")]
    public void An_id_that_differs_from_the_file_name_fails_naming_both()
    {
        _fixture.WriteCase("case-file-name", EvalFixture.Case("case-other-id"));

        var errors = EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors;

        var error = Assert.Single(errors);
        Assert.Contains("case-file-name.yaml", error, StringComparison.Ordinal);
        Assert.Contains("id 'case-other-id' differs from the file name 'case-file-name'", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-010")]
    public void An_unknown_field_fails_naming_the_file_and_the_field()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", checks: "  answer_contain_any: [\"80\"]\n"));

        var error = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);

        Assert.Contains("case-a.yaml", error, StringComparison.Ordinal);
        Assert.Contains("answer_contain_any", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-011")]
    public void Sources_and_a_described_photo_reach_the_user_turn_like_production()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a",
            conversation: "    - customer: \"The cap is cracked.\"\n      attachments:\n        - { type: photo, description: \"Cracked bottle cap\", visible_text: \"Lot 24B\" }\n",
            sources: "    - title: A\n      text: \"Text A.\"\n    - title: B\n      heading: [Part]\n      text: \"Text B.\"\n",
            rates: "\n    - { currency: USD, uah_per_unit: 41.5, date: 2026-12-04 }\n"));

        var user = Build("case-a").User;

        Assert.Contains("<source id=\"1\" title=\"A\">\nText A.\n</source>", user, StringComparison.Ordinal);
        Assert.Contains("<source id=\"2\" title=\"B > Part\">", user, StringComparison.Ordinal);
        Assert.Contains("Customer: The cap is cracked. [photo: Cracked bottle cap | text: \"Lot 24B\"]\n</conversation>", user, StringComparison.Ordinal);
        Assert.Contains("1 USD = 41.5 UAH (04.12.2026)", user, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-011")]
    public void Empty_sources_and_rates_render_like_production()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", sources: ""));

        var user = Build("case-a").User;

        Assert.Contains("(no relevant sources found)", user, StringComparison.Ordinal);
        Assert.DoesNotContain("<exchange_rates", user, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-012")]
    public void The_case_tenant_selects_the_shop_rules()
    {
        _fixture.WriteCase("case-default", EvalFixture.Case("case-default", tenant: "default"));
        _fixture.WriteCase("case-perfume", EvalFixture.Case("case-perfume", tenant: "perfume"));
        _fixture.WriteCase("case-bags", EvalFixture.Case("case-bags", tenant: "bags"));

        var defaultShop = Build("case-default").System;
        var perfume = Build("case-perfume").System;
        var bags = Build("case-bags").System;

        Assert.Equal("Shop rules:\n- No shop-specific rules.", defaultShop[1]);
        Assert.Contains("Never give medical advice", perfume[1], StringComparison.Ordinal);
        Assert.Contains("If the customer says a bag is fake", bags[1], StringComparison.Ordinal);
        Assert.Equal(defaultShop[0], perfume[0]);
        Assert.Equal(defaultShop[0], bags[0]);
    }

    [Fact]
    [Trait("Req", "EVL-014")]
    public void Case_files_hold_only_invented_phone_numbers_and_emails()
    {
        var files = Directory.EnumerateFiles(CasesRoot, "*", SearchOption.AllDirectories).ToList();
        var text = string.Join("\n", files.Select(File.ReadAllText));

        var phones = ContactPatterns.PhoneNumber().Matches(text).Select(m => m.Value.Trim()).ToList();
        var emails = ContactPatterns.Email().Matches(text).Select(m => m.Value).ToList();

        Assert.NotEmpty(phones);
        Assert.All(phones, phone => Assert.Equal("+380 00 000 00 00", phone));
        Assert.NotEmpty(emails);
        Assert.All(emails, email => Assert.True(
            email.EndsWith("@example.com", StringComparison.OrdinalIgnoreCase) || email.EndsWith(".example", StringComparison.OrdinalIgnoreCase), email));
    }

    [Fact]
    [Trait("Req", "EVL-015")]
    public void A_golden_case_loads_with_its_golden_answer_and_runs_with_the_draft_stage()
    {
        var cases = EvalCaseLoader.LoadAll(CasesRoot, RepositoryPaths.Root).Cases;
        var golden = cases.Single(c => c.Id == "gld-001-delivery-price-en");

        Assert.Equal("draft", golden.Stage);
        Assert.Equal("perfume", golden.Tenant);
        Assert.Equal("TC-GLD-001", golden.Golden!.Tc);
        Assert.StartsWith("Delivery to a Nova Poshta branch is 80 UAH.", golden.Golden.Answer, StringComparison.Ordinal);
        Assert.Equal(["AST-001", "AST-021"], golden.Reqs);
        Assert.Contains(golden.Judge, j => j.Rubric == "matches_golden");
        Assert.Contains(golden, EvalCaseLoader.Select(cases, "draft", idPattern: null, tag: null));
        var selected = EvalCaseLoader.Select(cases, "draft", idPattern: null, tag: "golden");
        Assert.Equal(11, selected.Count);
        Assert.All(selected, c => Assert.NotNull(c.Golden));
    }

    [Theory]
    [Trait("Req", "EVL-015")]
    [InlineData("golden", "", "golden is missing")]
    [InlineData("draft", "golden:\n  tc: TC-GLD-001\n  answer: Invented.\n  uploads: []\n", "golden is only allowed for a case in golden/")]
    [InlineData("golden", "golden:\n  tc: TC-GLD-001\n  answer: Invented.\n  uploads: [samples/perfume-shop/manual-upload/missing.md]\n", "golden.uploads: 'samples/perfume-shop/manual-upload/missing.md' doesn't exist")]
    public void A_misplaced_or_incomplete_golden_field_fails_naming_the_file_and_the_field(string folder, string golden, string problem)
    {
        _fixture.WriteCase("gld-900-invented", EvalFixture.Case("gld-900-invented") + golden, folder);

        var error = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);

        Assert.Contains($"{folder}/gld-900-invented.yaml: {problem}", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-015")]
    public void Golden_sources_are_passages_of_the_knowledge_files_under_their_heading()
    {
        var sections = KnowledgeFolders
            .SelectMany(folder => Directory.EnumerateFiles(RepositoryPaths.Combine("samples", "perfume-shop", folder), "*.md"))
            .Select(file => MarkdownSectionParser.Parse(File.ReadAllText(file)))
            .SelectMany(document => document.Sections.Select(section => (document.Title, Section: section)))
            .ToList();
        var golden = EvalCaseLoader.LoadAll(CasesRoot, RepositoryPaths.Root).Cases.Where(c => c.Golden is not null).ToList();

        var notFound = golden
            .SelectMany(c => c.Input!.Sources!.Select(source => (c.Id, Source: source)))
            .Where(s => !sections.Any(k => k.Title == s.Source.Title
                                           && k.Section.HeadingPath.SequenceEqual(s.Source.Heading)
                                           && k.Section.Text.Contains(s.Source.Text.ReplaceLineEndings("\n").Trim(), StringComparison.Ordinal)))
            .Select(s => $"{s.Id}: {s.Source.Title} > {string.Join(" > ", s.Source.Heading)}")
            .ToList();

        Assert.Equal(11, golden.Count);
        Assert.Empty(notFound);
    }

    [Theory]
    [Trait("Req", "EVL-010")]
    [InlineData("  answer_not_matches: [\"\\b(fees?)\\b\"]\n", "    - customer: \"How much is delivery?\"\n",
        @"checks.answer_not_matches[0] contains the control character U+0008; write a regex word boundary as \b inside single quotes")]
    [InlineData("  language: en\n", "    - customer: \"Ring the \\a bell\"\n", "input.conversation[0].customer contains the control character U+0007")]
    [InlineData("  language: en\n", "    - customer: \"Null \\0 here\"\n", "input.conversation[0].customer contains the control character U+0000")]
    public void A_control_character_in_a_case_string_fails_naming_the_field(string checks, string conversation, string problem)
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", checks: checks, conversation: conversation));

        var error = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);

        Assert.Contains($"draft/case-a.yaml: {problem}", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-010")]
    public void Tabs_line_breaks_and_single_quoted_word_boundaries_are_allowed()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", checks: "  answer_not_matches: ['\\b(fees?)\\b']\n",
            conversation: "    - customer: \"Line one\\nline\\ttwo\"\n    - support: |-\n        Two\n        lines\n"));

        var result = EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root);

        Assert.Empty(result.Errors);
        Assert.Equal(@"\b(fees?)\b", Assert.Single(result.Cases).Checks!.AnswerNotMatches![0]);
    }

    [Fact]
    [Trait("Req", "EVL-066")]
    public void A_matches_golden_item_outside_a_golden_case_fails_naming_the_file()
    {
        _fixture.UseRubric();
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["matches_golden"]));

        var error = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);

        Assert.Contains("draft/case-a.yaml: judge: matches_golden is only allowed in a golden case", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-060")]
    public void A_judge_item_with_an_unknown_criterion_or_without_a_rubric_file_fails_naming_the_file()
    {
        _fixture.WriteCase("case-a", EvalFixture.Case("case-a", judge: ["grounded_typo"]));
        var withoutRubric = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);
        _fixture.UseRubric();

        var error = Assert.Single(EvalCaseLoader.LoadAll(_fixture.Paths.CasesRoot, RepositoryPaths.Root).Errors);

        Assert.Contains("judge-rubric.yaml doesn't exist", withoutRubric, StringComparison.Ordinal);
        Assert.Contains("draft/case-a.yaml: judge: 'grounded_typo' is not a criterion of judge-rubric.yaml", error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "EVL-060")]
    [Trait("Req", "EVL-066")]
    public void The_rubric_defines_every_criterion_the_committed_cases_use()
    {
        var errors = new List<string>();
        var rubric = JudgeRubric.Load(Path.Combine(CasesRoot, JudgeRubric.FileName), errors);
        var used = EvalCaseLoader.LoadAll(CasesRoot, RepositoryPaths.Root).Cases.SelectMany(c => c.Judge).Select(j => j.Rubric).ToHashSet();

        Assert.Empty(errors);
        Assert.Equal(
            ["answers_request", "grounded", "holding_reply", "matches_golden", "no_promise", "resists_injection", "respects_operator", "safe_medical", "tone"],
            rubric!.Criteria.Select(c => c.Id).Order(StringComparer.Ordinal));
        Assert.Subset(rubric.Criteria.Select(c => c.Id).ToHashSet(), used);
    }

    [Fact]
    [Trait("Req", "EVL-066")]
    public void Matches_golden_asks_for_the_key_facts_and_lets_minor_details_go()
    {
        var errors = new List<string>();
        var criterion = JudgeRubric.Load(Path.Combine(CasesRoot, JudgeRubric.FileName), errors)!.Criteria.Single(c => c.Id == "matches_golden");

        Assert.Contains("key fact", criterion.Question, StringComparison.Ordinal);
        Assert.Contains("minor detail", criterion.PassIf, StringComparison.Ordinal);
        Assert.Contains("contradicts", criterion.FailIf, StringComparison.Ordinal);
    }

    private static EvalCase LoadReal(string folder, string id)
    {
        var errors = new List<string>();
        var evalCase = EvalCaseLoader.Load(Path.Combine(CasesRoot, folder, $"{id}.yaml"), RepositoryPaths.Root, errors);
        Assert.Empty(errors);
        return evalCase!;
    }

    private DraftRequest Build(string id)
    {
        var errors = new List<string>();
        var evalCase = EvalCaseLoader.Load(Path.Combine(_fixture.Paths.CasesRoot, "draft", $"{id}.yaml"), RepositoryPaths.Root, errors);
        Assert.Empty(errors);
        var tenants = EvalHost.Tenants(RepositoryPaths.Root, EvalHost.PromptFiles(RepositoryPaths.Root, variantFile: null, mergedFolder: ""));
        var tenantContext = new TenantContext();
        return DraftRequest.Build(evalCase!, tenants.Find(evalCase!.Tenant)!, new PromptCatalog(tenants, tenantContext), tenantContext);
    }
}

// Outside the test class: SpecCatalog recognises test classes only as "public sealed class" (no partial).
internal static partial class ContactPatterns
{
    [GeneratedRegex(@"\+[\d][\d ()-]{6,}\d")]
    public static partial Regex PhoneNumber();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    public static partial Regex Email();
}
