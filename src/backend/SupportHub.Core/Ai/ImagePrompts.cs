using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SupportHub.Common.Extensions;
using SupportHub.Common.Helpers;

namespace SupportHub.Core.Ai;

/// <summary>The parsed and cleaned answer of an image description call (IMG-013, IMG-014).</summary>
public sealed record ImageDescription(string Kind, string Description, string Language, string VisibleText);

/// <summary>Prompt, schema and parsing for describing one image (IMG-013, IMG-014, IMG-018).</summary>
internal static class ImagePrompts
{
    public const int DescriptionMaxLength = 300;
    public const int VisibleTextMaxLength = 500;

    public static readonly string[] Kinds = ["product_photo", "damage_photo", "screenshot", "order_or_receipt", "document", "other"];

    public static JsonObject Schema => new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["properties"] = new JsonObject
        {
            ["kind"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. Kinds.Select(k => JsonValue.Create(k))]) },
            ["description"] = new JsonObject { ["type"] = "string" },
            ["language"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("uk", "en") },
            ["visible_text"] = new JsonObject { ["type"] = "string" }
        },
        ["required"] = new JsonArray("kind", "description", "language", "visible_text")
    };

    /// <summary>The image block first, then the customer's recent text (masked) as context.</summary>
    /// <param name="customerTexts">Caption and recent customer messages, oldest first.</param>
    public static JsonArray UserContent(byte[] image, string mimeType, IEnumerable<string> customerTexts)
    {
        var context = new StringBuilder("<customer_text>\n");
        foreach (var text in customerTexts.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            context.AppendLine(PiiMasker.Mask(text.Trim()));
        }
        context.Append("</customer_text>\n\nDescribe the image.");

        return
        [
            new JsonObject
            {
                ["type"] = "image",
                ["source"] = new JsonObject
                {
                    ["type"] = "base64",
                    ["media_type"] = mimeType,
                    ["data"] = Convert.ToBase64String(image)
                }
            },
            new JsonObject { ["type"] = "text", ["text"] = context.ToString() }
        ];
    }

    /// <summary>IMG-014: masks personal data and cuts the fields to their maximum length.</summary>
    public static ImageDescription Read(JsonElement output)
    {
        string Field(string name) =>
            output.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!.Trim() : "";

        var kind = Field("kind");
        var language = Field("language");
        return new ImageDescription(
            Kinds.Contains(kind) ? kind : "other",
            PiiMasker.Mask(Field("description")).Truncate(DescriptionMaxLength),
            language == "uk" ? "uk" : "en",
            PiiMasker.Mask(Field("visible_text")).Truncate(VisibleTextMaxLength));
    }
}
