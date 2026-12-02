using System.Text;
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
[Tags("Webhooks")]
public sealed class WebhooksController : ControllerBase
{
    private const string TelegramSecretHeader = "X-Telegram-Bot-Api-Secret-Token";
    private const string ViberSignatureHeader = "X-Viber-Content-Signature";

    [HttpPost("telegram")]
    public async Task<IResult> Telegram([FromServices] IOptions<TelegramOptions> options, [FromServices] TelegramUpdateProcessor processor, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return Results.NotFound();
        }
        if (!WebhookSignature.SecretMatches(Request.Headers[TelegramSecretHeader], settings.WebhookSecret))
        {
            return Results.Unauthorized();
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
    public async Task<IResult> Viber([FromServices] IOptions<ViberOptions> options, [FromServices] ViberWebhookProcessor processor, CancellationToken ct)
    {
        var settings = options.Value;
        if (!settings.IsEnabled)
        {
            return Results.NotFound();
        }

        var body = await WebhookBody.ReadAsync(Request, ct);
        if (!WebhookSignature.IsValid(body, Request.Headers[ViberSignatureHeader], settings.AuthToken))
        {
            return Results.Unauthorized();
        }
        using var document = WebhookBody.ParseObject(body);
        if (document is null)
        {
            return Results.BadRequest();
        }
        await processor.ProcessAsync(document.RootElement, Encoding.UTF8.GetString(body), ct);
        return Results.Ok();
    }
}
