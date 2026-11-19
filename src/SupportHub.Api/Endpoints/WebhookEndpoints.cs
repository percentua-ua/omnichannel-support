using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using SupportHub.Infrastructure.Channels;
using SupportHub.Infrastructure.Channels.Instagram;
using SupportHub.Infrastructure.Channels.Meta;
using SupportHub.Infrastructure.Channels.Telegram;
using SupportHub.Infrastructure.Channels.Viber;
using SupportHub.Infrastructure.Channels.WhatsApp;

namespace SupportHub.Api.Endpoints;

/// <summary>
/// Inbound channel webhooks. A non-2xx response makes the channel redeliver; ingestion is idempotent, so that's safe.
/// </summary>
internal static class WebhookEndpoints
{
    private const string TelegramSecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    private const string MetaSignatureHeader = "X-Hub-Signature-256";
    private const string ViberSignatureHeader = "X-Viber-Content-Signature";

    private delegate Task ProcessJson(HttpContext http, JsonElement payload, string raw, CancellationToken ct);

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        var webhooks = app.MapGroup("/webhooks").WithTags("Webhooks");

        webhooks.MapPost("/telegram", async (
            HttpRequest request,
            IOptions<TelegramOptions> options,
            TelegramUpdateProcessor processor,
            CancellationToken ct) =>
        {
            var settings = options.Value;
            if (!settings.IsEnabled || settings.Mode != TelegramMode.Webhook)
            {
                return Results.NotFound();
            }
            if (!WebhookSignature.SecretMatches(request.Headers[TelegramSecretHeader], settings.WebhookSecret))
            {
                return Results.Unauthorized();
            }

            using var reader = new StreamReader(request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct);
            var update = TelegramUpdateProcessor.Parse(body);
            if (update is null)
            {
                return Results.BadRequest();
            }

            await processor.ProcessAsync(update, body, ct);
            return Results.Ok();
        });

        MapMeta(webhooks, "/whatsapp",
            http => http.RequestServices.GetRequiredService<IOptions<WhatsAppOptions>>().Value.IsEnabled,
            (http, payload, raw, ct) => http.RequestServices.GetRequiredService<WhatsAppWebhookProcessor>().ProcessAsync(payload, raw, ct));

        MapMeta(webhooks, "/instagram",
            http => http.RequestServices.GetRequiredService<IOptions<InstagramOptions>>().Value.IsEnabled,
            (http, payload, raw, ct) => http.RequestServices.GetRequiredService<InstagramWebhookProcessor>().ProcessAsync(payload, raw, ct));

        webhooks.MapPost("/viber", async (HttpContext http, IOptions<ViberOptions> options, ViberWebhookProcessor processor, CancellationToken ct) =>
        {
            var settings = options.Value;
            if (!settings.IsEnabled)
            {
                return Results.NotFound();
            }
            return await HandleSignedJsonAsync(http, ViberSignatureHeader, settings.AuthToken, prefix: "",
                (_, payload, raw, token) => processor.ProcessAsync(payload, raw, token), ct);
        });

        return app;
    }

    /// <summary>CHN-025 verification handshake and CHN-026 signed deliveries.</summary>
    private static void MapMeta(RouteGroupBuilder webhooks, string path, Func<HttpContext, bool> isEnabled, ProcessJson process)
    {
        webhooks.MapGet(path, (HttpContext http, IOptions<MetaOptions> meta) =>
        {
            if (!isEnabled(http))
            {
                return Results.NotFound();
            }
            var query = http.Request.Query;
            return query["hub.mode"] == "subscribe" && WebhookSignature.SecretMatches(query["hub.verify_token"], meta.Value.VerifyToken)
                ? Results.Text(query["hub.challenge"].ToString(), "text/plain")
                : Results.StatusCode(StatusCodes.Status403Forbidden);
        })
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        webhooks.MapPost(path, async (HttpContext http, IOptions<MetaOptions> meta, CancellationToken ct) =>
            isEnabled(http)
                ? await HandleSignedJsonAsync(http, MetaSignatureHeader, meta.Value.AppSecret, prefix: "sha256=", process, ct)
                : Results.NotFound());
    }

    private static async Task<IResult> HandleSignedJsonAsync(
        HttpContext http, string header, string secret, string prefix, ProcessJson process, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, ct);
        var body = buffer.ToArray();
        if (!WebhookSignature.IsValid(body, http.Request.Headers[header], secret, prefix))
        {
            return Results.Unauthorized();
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest();
            }
            await process(http, document.RootElement, Encoding.UTF8.GetString(body), ct);
            return Results.Ok();
        }
    }
}
