using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SupportHub.Common.Enums;
using SupportHub.Common.Helpers;
using SupportHub.Core.Knowledge;
using SupportHub.DataLayer.Entities;

namespace SupportHub.Core.Ai;

internal static class DraftPrompts
{
    /// <summary>
    /// The rules every shop shares, then the tenant's shop rules. Both blocks are byte-stable per tenant, so each tenant
    /// keeps one cached prompt prefix.
    /// </summary>
    public static IReadOnlyList<string> DraftSystemBlocks(PromptCatalog prompts) =>
        [prompts.Get(PromptCatalog.DraftSystem), $"Shop rules:\n{prompts.Get(PromptCatalog.ShopRules)}"];

    /// <summary>Structured-output schema of the draft (DRF-005): all fields required, no numeric constraints.</summary>
    public static JsonObject DraftSchema => new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        // language comes first so the model fixes the reply language before it writes the answer (AST-020): with answer
        // first, a conversation full of Ukrainian context (Nova Poshta, Ukrainian law) pulled English replies into Ukrainian.
        ["properties"] = new JsonObject
        {
            ["language"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "ISO 639-1 code of the customer's latest message; the answer must be written in this language."
            },
            ["answer"] = new JsonObject { ["type"] = "string", ["description"] = "Reply text for the customer." },
            ["source_ids"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = new JsonObject { ["type"] = "integer" },
                ["description"] = "Ids of the sources used."
            },
            ["confidence"] = new JsonObject { ["type"] = "number", ["description"] = "0 to 1." },
            ["needs_human"] = new JsonObject { ["type"] = "boolean" },
            ["reason"] = new JsonObject { ["type"] = "string", ["description"] = "Why a human is needed, or a short note for the operator." },
            ["uncovered"] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = "For the operator only: what the customer asked that the sources don't answer; empty if nothing."
            }
        },
        ["required"] = new JsonArray("language", "answer", "source_ids", "confidence", "needs_human", "reason", "uncovered")
    };

    public static string Transcript(IEnumerable<Message> chronological)
    {
        var builder = new StringBuilder();
        foreach (var message in chronological)
        {
            var who = message.Direction == MessageDirection.Inbound ? "Customer" : "Support";
            var attachments = message.Attachments.Count > 0
                ? " " + string.Join(' ', message.Attachments.Select(RenderAttachment))
                : "";
            builder.Append(who).Append(": ").Append(PiiMasker.Mask(message.Text)).AppendLine(attachments);
        }
        return builder.ToString().TrimEnd();
    }

    /// <summary>IMG-020: <c>[photo: description | text: "visible text"]</c> for described images, <c>[type]</c> otherwise.</summary>
    internal static string RenderAttachment(Attachment attachment)
    {
        if (attachment.DescribeStatus != ImageDescribeStatus.Done || string.IsNullOrWhiteSpace(attachment.Description))
        {
            return $"[{attachment.Type}]";
        }
        var text = string.IsNullOrWhiteSpace(attachment.VisibleText)
            ? ""
            : $" | text: \"{attachment.VisibleText.ReplaceLineEndings(" ").Replace('"', '\'')}\"";
        return $"[{attachment.Type}: {attachment.Description.ReplaceLineEndings(" ")}{text}]";
    }

    /// <param name="rates">Official NBU rates (DRF-012); the block is left out when there are none.</param>
    public static string DraftUser(string transcript, IReadOnlyList<KnowledgeHit> hits, IReadOnlyList<ExchangeRate> rates)
    {
        var builder = new StringBuilder("<sources>\n");
        for (var i = 0; i < hits.Count; i++)
        {
            var chunk = hits[i].Chunk;
            var heading = chunk.HeadingPath.Count > 0 ? $" > {string.Join(" > ", chunk.HeadingPath)}" : "";
            builder.Append(CultureInfo.InvariantCulture, $"<source id=\"{i + 1}\" title=\"{Escape(chunk.Title + heading)}\">\n")
                .Append(chunk.Text)
                .Append("\n</source>\n");
        }
        if (hits.Count == 0)
        {
            builder.Append("(no relevant sources found)\n");
        }
        builder.Append("</sources>\n\n");
        if (rates.Count > 0)
        {
            builder.Append("<exchange_rates source=\"National Bank of Ukraine, official\">\n");
            foreach (var rate in rates)
            {
                builder.Append(CultureInfo.InvariantCulture,
                    $"1 {rate.Currency} = {rate.UahPerUnit.ToString("0.####", CultureInfo.InvariantCulture)} UAH ({rate.Date:dd.MM.yyyy})\n");
            }
            builder.Append("</exchange_rates>\n\n");
        }
        builder.Append("<conversation>\n")
            .Append(transcript)
            .Append("\n</conversation>\n\nDraft the next support reply to the customer's latest message(s).");
        return builder.ToString();
    }

    private static string Escape(string value) => value.Replace("\"", "'");
}
