using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SupportHub.Common.Enums;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Ai;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;
using SupportHub.Evals.Cases;

namespace SupportHub.Evals.Running;

/// <summary>
/// The draft request of one case, built by the production prompt code (EVL-002): only the message history, the
/// knowledge hits and the rates come from the case instead of MongoDB, retrieval and the NBU API.
/// </summary>
internal sealed record DraftRequest(
    EvalCase Case, IReadOnlyList<string> System, string User, List<Message> History, IReadOnlyList<KnowledgeHit> Hits, string SystemHash)
{
    private static readonly DateTime ConversationStart = new(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);

    public static DraftRequest Build(EvalCase evalCase, TenantInfo tenant, PromptCatalog prompts, ITenantContext tenantContext)
    {
        using var entered = tenantContext.Enter(tenant);
        var input = evalCase.Input!;
        var history = ToMessages(evalCase.Id, input.Conversation!);
        var hits = ToHits(evalCase.Id, input.Sources!);
        var rates = input.ExchangeRates!
            .Select(r => new ExchangeRate(r.Currency, r.UahPerUnit, DateOnly.ParseExact(r.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture)))
            .ToList();
        var system = DraftPrompts.DraftSystemBlocks(prompts);
        var user = DraftPrompts.DraftUser(DraftPrompts.Transcript(history), hits, rates);
        return new DraftRequest(evalCase, system, user, history, hits, Hash(string.Join("\n\n", system)));
    }

    /// <summary>
    /// Worst-case cost of one call (EVL-004 dry run, EVL-050 for failed calls): prompt characters / 3 input tokens and
    /// <c>MaxTokens</c> output tokens at the model's price.
    /// </summary>
    public double UpperBoundCostUsd(AnthropicOptions anthropic) =>
        AnthropicClient.EstimateCostUsd(
            new TokenUsage((System.Sum(s => s.Length) + User.Length) / 3, anthropic.MaxTokens, 0, 0),
            anthropic.Prices.GetValueOrDefault(anthropic.Model));

    public static string Hash(string text) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static List<Message> ToMessages(string caseId, List<ConversationItem> conversation) =>
        conversation.Select((item, i) => new Message
        {
            Id = $"{caseId}-m{i + 1}",
            ConversationId = caseId,
            Direction = item.Customer is not null ? MessageDirection.Inbound : MessageDirection.Outbound,
            AuthorType = item.Customer is not null ? AuthorType.Customer : AuthorType.Operator,
            Text = item.Customer ?? item.Support!,
            Attachments = item.Attachments
                .Select(a => new Attachment(a.Type, null, null, null)
                {
                    DescribeStatus = ImageDescribeStatus.Done,
                    Description = a.Description,
                    VisibleText = a.VisibleText
                })
                .ToList(),
            CreatedAt = ConversationStart.AddMinutes(i),
            SentAt = ConversationStart.AddMinutes(i)
        }).ToList();

    private static List<KnowledgeHit> ToHits(string caseId, List<SourceItem> sources) =>
        sources.Select((source, i) => new KnowledgeHit(
            new KnowledgeChunk { Id = $"{caseId}#{i + 1}", Title = source.Title, HeadingPath = source.Heading, Text = source.Text, Url = "" },
            1.0)).ToList();
}
