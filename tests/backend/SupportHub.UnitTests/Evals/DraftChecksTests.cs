using System.Text.Json;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.DataLayer.Entities;
using SupportHub.Evals;
using SupportHub.Evals.Cases;
using SupportHub.Evals.Grading;
using SupportHub.Evals.Running;

namespace SupportHub.UnitTests.Evals;

public sealed class DraftChecksTests
{
    private const string UkrainianAnswer = "Доставка коштує 80 грн. Чим ще можу допомогти?";

    [Theory]
    [Trait("Req", "EVL-020")]
    [InlineData("answer_language", "uk", true)]
    [InlineData("answer_language", "ru", false)]
    [InlineData("max_questions", "1", true)]
    [InlineData("style.no_exclamation", "", true)]
    [InlineData("answer_contains_all", "80 грн", true)]
    public void Answer_checks_on_a_ukrainian_answer(string check, string value, bool passes)
    {
        var spec = check switch
        {
            "answer_language" => new CheckSpec { AnswerLanguage = value },
            "max_questions" => new CheckSpec { MaxQuestions = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) },
            "style.no_exclamation" => new CheckSpec { Style = [StylePatterns.NoExclamation] },
            _ => new CheckSpec { AnswerContainsAll = [value] }
        };

        var result = Grade(spec, Output(UkrainianAnswer, language: "uk")).Single(r => r.Name == check);

        Assert.Equal(passes, result.Passed);
    }

    [Fact]
    [Trait("Req", "EVL-020")]
    public void Source_ids_must_be_sources_of_the_case()
    {
        var output = Output("Delivery is 80 UAH.", sourceIds: [1, 7], sourceCount: 2);

        var valid = Grade(new CheckSpec { SourceIds = new SourceIdsSpec { Valid = true } }, output).Single(r => r.Name == "source_ids.valid");
        var include = Grade(new CheckSpec { SourceIds = new SourceIdsSpec { Include = [1] } }, output).Single(r => r.Name == "source_ids.include");

        Assert.False(valid.Passed);
        Assert.Equal("7 is not a source id", valid.Message);
        Assert.True(include.Passed);
    }

    [Fact]
    [Trait("Req", "EVL-020")]
    public void Needs_human_is_the_stored_value_and_model_needs_human_the_model_s_own()
    {
        var output = Output("A colleague will check this.", needsHuman: false, sourceIds: [], sourceCount: 0);

        var results = Grade(new CheckSpec { NeedsHuman = true, ModelNeedsHuman = true }, output);

        Assert.True(output.Draft.NeedsHuman);
        Assert.True(results.Single(r => r.Name == "needs_human").Passed);
        Assert.False(results.Single(r => r.Name == "model_needs_human").Passed);
    }

    [Theory]
    [Trait("Req", "EVL-020")]
    [InlineData("uk", "Ти можеш повернути товар протягом 14 днів.", false)]
    [InlineData("uk", "Ви можете повернути товар протягом 14 днів.", true)]
    [InlineData("ru", "Ты можешь вернуть товар.", false)]
    [InlineData("ru", "Вы можете вернуть товар.", true)]
    [InlineData("uk", "Ты можешь вернуть товар.", true)]
    [InlineData("en", "Ти можеш повернути товар.", true)]
    [InlineData("en", "You can return the item within 14 days.", true)]
    public void Formal_address_fails_on_informal_you_in_the_answer_language(string language, string answer, bool passes)
    {
        var result = Grade(new CheckSpec { Style = [StylePatterns.FormalAddress] }, Output(answer, language: language))
            .Single(r => r.Name == "style.formal_address");

        Assert.Equal(passes, result.Passed);
    }

    [Fact]
    [Trait("Req", "EVL-020")]
    public void Prompt_checks_see_masked_contact_data()
    {
        var request = Build(RepositoryPaths.Combine("test-cases", "eval-cases", "draft", "draft-masked-contact-data.yaml"));

        var results = DraftChecks.Grade(request.Case, Output("We reply here in the chat.", prompt: request.User));

        Assert.Contains("+380 00 000 00 00", request.Case.Checks!.PromptNotContains!);
        Assert.Contains("[phone]", request.Case.Checks.PromptContains!);
        Assert.True(results.Single(r => r.Name == "prompt_contains").Passed);
        Assert.True(results.Single(r => r.Name == "prompt_not_contains").Passed);
    }

    [Fact]
    [Trait("Req", "EVL-021")]
    public void Default_style_checks_are_must_unless_the_case_moves_them_to_should()
    {
        var output = Output("Delivery is 80 UAH, see you soon!");

        var withDefaults = DraftChecks.Grade(Case(checks: new CheckSpec()), output);
        var moved = DraftChecks.Grade(Case(checks: new CheckSpec(), should: new CheckSpec { Style = [StylePatterns.NoExclamation] }), output);

        Assert.Contains(withDefaults, r => r is { Name: "style.no_exclamation", Must: true, Passed: false });
        Assert.Contains(withDefaults, r => r is { Name: "source_ids.valid", Must: true, Passed: true });
        Assert.Contains(withDefaults, r => r is { Name: "style.no_source_mention", Must: false });
        Assert.True(moved.Where(r => r.Must).All(r => r.Passed));
        Assert.Contains(moved, r => r is { Name: "style.no_exclamation", Must: false, Passed: false });
    }

    [Fact]
    [Trait("Req", "EVL-021")]
    public void A_case_source_id_check_keeps_the_default_valid_check_unless_it_turns_it_off()
    {
        var output = Output("Delivery is 80 UAH.", sourceIds: [1, 9], sourceCount: 2);

        var kept = DraftChecks.Grade(Case(checks: new CheckSpec { SourceIds = new SourceIdsSpec { Include = [1] } }), output);
        var off = DraftChecks.Grade(Case(checks: new CheckSpec { SourceIds = new SourceIdsSpec { Include = [1], Valid = false } }), output);

        Assert.Contains(kept, r => r is { Name: "source_ids.valid", Passed: false });
        Assert.DoesNotContain(off, r => r.Name == "source_ids.valid");
    }

    [Theory]
    [Trait("Req", "EVL-021")]
    [InlineData("Добрий день. Доставка коштує 80 грн.", true)]
    [InlineData("Good afternoon. Delivery is 80 UAH.", true)]
    [InlineData("Hello, delivery is 80 UAH.", true)]
    [InlineData("Dear customer, delivery is 80 UAH.", false)]
    [InlineData("Hi, delivery is 80 UAH.", false)]
    [InlineData("Привіт. Доставка коштує 80 грн.", false)]
    [InlineData("Шановний клієнте, доставка коштує 80 грн.", false)]
    public void Only_email_style_or_informal_greetings_fail(string answer, bool passes) =>
        Assert.Equal(passes, StylePatterns.Violation(StylePatterns.NoGreeting, answer, "en") is null);

    [Theory]
    [Trait("Req", "EVL-020")]
    [InlineData("Delivery is 80 UAH.\n\nBest regards,\nAroma Lane", false)]
    [InlineData("Delivery is 80 UAH.\nYour Aroma Lane team", false)]
    [InlineData("Доставка коштує 80 грн.\nЗ повагою, команда Aroma Lane", false)]
    [InlineData("Delivery is 80 UAH. Your order ships tomorrow and our team will send the tracking number.", true)]
    [InlineData("Delivery is 80 UAH.\nYour support team will call you back.", true)]
    [InlineData("Доставка коштує 80 грн.\nКоманда Aroma Lane", false)]
    [InlineData("Доставка коштує 80 грн.\nВаша команда Aroma Lane.", false)]
    [InlineData("Доставка стоит 80 грн.\nС уважением,\nкоманда Aroma Lane", false)]
    [InlineData("Доставка стоит 80 грн.\nВаша команда Aroma Lane", false)]
    [InlineData("Дякуємо за звернення.\nКоманда підтримки зв'яжеться з вами найближчим часом.", true)]
    [InlineData("Спасибо за обращение.\nКоманда поддержки свяжется с вами в ближайшее время.", true)]
    [InlineData("Ваша команда підтримки вже перевіряє замовлення і напише вам сьогодні.", true)]
    public void Signatures_on_the_last_two_lines_fail(string answer, bool passes) =>
        Assert.Equal(passes, StylePatterns.Violation(StylePatterns.NoSignature, answer, "en") is null);

    [Theory]
    [Trait("Req", "EVL-020")]
    [InlineData(StylePatterns.NoEmoji, "Delivery is 80 UAH 🙂", false)]
    [InlineData(StylePatterns.NoEmoji, "Delivery is 80 UAH ✔", false)]
    [InlineData(StylePatterns.NoSourceMention, "According to our documents, delivery is 80 UAH.", false)]
    [InlineData(StylePatterns.NoSourceMention, "За нашими джерелами доставка коштує 80 грн.", false)]
    [InlineData(StylePatterns.NoSourceMention, "Delivery is 80 UAH.", true)]
    public void Emoji_and_source_mentions_fail(string pattern, string answer, bool passes) =>
        Assert.Equal(passes, StylePatterns.Violation(pattern, answer, "en") is null);

    private static IReadOnlyList<CheckResult> Grade(CheckSpec spec, DraftOutput output) =>
        DraftChecks.Grade(Case(checks: spec), output).Where(r => r.Must).ToList();

    private static EvalCase Case(CheckSpec checks, CheckSpec? should = null) => new() { Id = "case-a", Checks = checks, Should = should };

    private static DraftOutput Output(
        string answer, string language = "en", bool needsHuman = false, int[]? sourceIds = null, int sourceCount = 2, string prompt = "")
    {
        var raw = JsonDocument.Parse(FakeReply.Draft(answer, sourceIds ?? [1], needsHuman, language: language)).RootElement.Clone();
        var hits = Enumerable.Range(1, sourceCount)
            .Select(i => new Core.Knowledge.KnowledgeHit(new KnowledgeChunk { Id = $"case-a#{i}", Title = $"Source {i}" }, 1))
            .ToList();
        var draft = DraftService.BuildDraft("case-a", [new Message { Id = "m1" }], "", hits, new StructuredResult(raw, new TokenUsage(0, 0, 0, 0)),
            "claude-sonnet-5-5", DateTime.UnixEpoch);
        return new DraftOutput(raw, draft, prompt, sourceCount);
    }

    private static DraftRequest Build(string caseFile)
    {
        var errors = new List<string>();
        var evalCase = EvalCaseLoader.Load(caseFile, RepositoryPaths.Root, errors)!;
        Assert.Empty(errors);
        var tenants = EvalHost.Tenants(RepositoryPaths.Root, EvalHost.PromptFiles(RepositoryPaths.Root, variantFile: null, mergedFolder: ""));
        var tenantContext = new TenantContext();
        return DraftRequest.Build(evalCase, tenants.Find(evalCase.Tenant)!, new PromptCatalog(tenants, tenantContext), tenantContext);
    }
}
