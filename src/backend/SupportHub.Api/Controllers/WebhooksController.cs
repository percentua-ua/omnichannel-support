using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupportHub.Common.Helpers;
using SupportHub.Integrations.Telegram;
using SupportHub.Integrations.Viber;

namespace SupportHub.Api.Controllers;

/// <summary>
/// Per-tenant channel webhooks. A non-2xx response makes the channel redeliver; ingestion is idempotent, so that's safe.
/// </summary>
[ApiController]
[Route("webhooks/{tenantId}")]
[AllowAnonymous]
[Tags("Webhooks")]
public sealed class WebhooksController(ILogger<WebhooksController> logger) : ControllerBase
{
    private const string TelegramSecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    private const string ViberSignatureHeader = "X-Viber-Content-Signature";

    [HttpPost("telegram")]
    public async Task<IResult> Telegram(string tenantId, [FromServices] IOptions<TelegramOptions> options, [FromServices] TelegramUpdateProcessor processor, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return Results.NotFound();
        }
        // CHN-016: the secret derived from the bot token (CHN-015), compared in constant time before the body is read.
        if (!WebhookSignature.SecretMatches(Request.Headers[TelegramSecretHeader], settings.WebhookSecret))
        {
            return Rejected(tenantId, "telegram", TelegramSecretHeader);
        }

        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(ct);
        var update = TelegramUpdateProcessor.Parse(body);
        if (update is null)
        {
            return Results.BadRequest();
        }

        await processor.ProcessAsync(update, body, ct);
        return Results.Ok();
    }

    [HttpPost("viber")]
    public async Task<IResult> Viber(string tenantId, [FromServices] IOptions<ViberOptions> options, [FromServices] ViberWebhookProcessor processor, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return Results.NotFound();
        }

        // CHN-050: the signature covers the exact bytes, so the raw body is read before anything parses it.
        var body = await WebhookBody.ReadAsync(Request, ct);
        if (!WebhookSignature.IsValid(body, Request.Headers[ViberSignatureHeader], settings.AuthToken))
        {
            return Rejected(tenantId, "viber", ViberSignatureHeader);
        }
        using var document = WebhookBody.ParseObject(body);
        if (document is null)
        {
            return Results.BadRequest();
        }
        await processor.ProcessAsync(document.RootElement, Encoding.UTF8.GetString(body), ct);
        return Results.Ok();
    }

    /// <summary>Logs the rejection without the payload or the header value (they may hold customer data or a guess at the secret).</summary>
    private IResult Rejected(string tenantId, string channel, string header)
    {
        logger.LogWarning("{Channel} webhook of tenant {TenantId} rejected: {Header} missing or wrong (present: {Present})",
            channel, tenantId, header, Request.Headers.ContainsKey(header));
        return Results.Unauthorized();
    }
}
