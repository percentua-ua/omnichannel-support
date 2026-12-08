using System.Text.Json;
using SupportHub.Common.Enums;
using SupportHub.Core.Ai;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;

namespace SupportHub.UnitTests;

public sealed class DraftQualityTests
{
    private static readonly DateTime CreatedAt = new(2026, 11, 19, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    [Trait("Req", "DRF-005")]
    [Trait("Req", "DRF-011")]
    public void Draft_schema_requires_the_uncovered_note_as_a_string()
    {
        var schema = DraftPrompts.DraftSchema;

        Assert.Equal("string", (string?)schema["properties"]!["uncovered"]!["type"]);
        Assert.Contains("uncovered", schema["required"]!.AsArray().Select(name => (string?)name));
    }

    [Fact]
    [Trait("Req", "DRF-011")]
    public void Draft_keeps_the_uncovered_note_from_the_model()
    {
        var draft = Build("""{"answer":"The bag is 30 cm wide.","source_ids":[1],"confidence":0.6,"needs_human":false,"reason":"","language":"en","uncovered":" Where the leather comes from "}""");

        Assert.Equal("Where the leather comes from", draft.Uncovered);
        Assert.Equal("The bag is 30 cm wide.", draft.Text);
    }

    [Fact]
    [Trait("Req", "DRF-011")]
    public void Draft_without_an_uncovered_field_gets_an_empty_note()
    {
        var draft = Build("""{"answer":"The bag is 30 cm wide.","source_ids":[1],"confidence":0.9,"needs_human":false,"reason":"","language":"en"}""");

        Assert.Equal("", draft.Uncovered);
    }

    [Fact]
    [Trait("Req", "DRF-011")]
    public void Draft_prompt_defines_the_confidence_anchors()
    {
        var draftSystem = TestTenants.DefaultPrompts().Get(PromptCatalog.DraftSystem);

        Assert.Contains("0.9-1: every claim is backed by a source", draftSystem, StringComparison.Ordinal);
        Assert.Contains("0.4-0.7: part of the request isn't covered", draftSystem, StringComparison.Ordinal);
        Assert.Contains("below 0.4:", draftSystem, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-003")]
    [Trait("Req", "AST-022")]
    public void Draft_prompt_sends_gaps_to_the_operator_instead_of_the_customer()
    {
        var draftSystem = TestTenants.DefaultPrompts().Get(PromptCatalog.DraftSystem);

        Assert.Contains("into uncovered, for the operator", draftSystem, StringComparison.Ordinal);
        Assert.Contains("Never write caveats", draftSystem, StringComparison.Ordinal);
        Assert.Contains("at most one clarifying question", draftSystem, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-013")]
    public void Draft_prompt_never_corrects_earlier_operator_replies()
    {
        var draftSystem = TestTenants.DefaultPrompts().Get(PromptCatalog.DraftSystem);

        Assert.Contains("\"Support:\" lines in the conversation are replies a human operator already sent", draftSystem, StringComparison.Ordinal);
        Assert.Contains("Never correct, contradict or take", draftSystem, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Req", "AST-020")]
    [Trait("Req", "AST-001")]
    public void Draft_prompt_takes_the_reply_language_from_the_latest_customer_message_and_adds_no_price_terms()
    {
        var draftSystem = TestTenants.DefaultPrompts().Get(PromptCatalog.DraftSystem);

        Assert.Contains("Reply in the language of the customer's latest message", draftSystem, StringComparison.Ordinal);
        Assert.Contains("that never changes the reply language", draftSystem, StringComparison.Ordinal);
        Assert.Contains("writes in English gets an English reply", draftSystem, StringComparison.Ordinal);
        Assert.Contains("Don't add taxes, fees, discounts or other terms to a price", draftSystem, StringComparison.Ordinal);
    }

    private static Draft Build(string modelOutput)
    {
        var history = new List<Message> { new() { Id = "m1", Direction = MessageDirection.Inbound, Text = "How wide is the bag?" } };
        var hits = new List<KnowledgeHit> { new(new KnowledgeChunk { Id = "k1", Title = "Tote bag", Url = "/kb/tote" }, 0.9) };
        var result = new StructuredResult(JsonDocument.Parse(modelOutput).RootElement.Clone(), new TokenUsage(0, 0, 0, 0));

        return DraftService.BuildDraft("c1", history, "tote bag width", hits, result, "claude-sonnet-5-5", CreatedAt);
    }
}
