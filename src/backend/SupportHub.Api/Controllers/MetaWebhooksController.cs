using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupportHub.Common.Helpers;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using SupportHub.Integrations.Instagram;
using SupportHub.Integrations.Meta;
using SupportHub.Integrations.WhatsApp;

namespace SupportHub.Api.Controllers;

/// <summary>
/// WhatsApp and Instagram webhooks arrive at shared URLs and are routed by recipient. Every tenant has its own Meta
/// settings, so the handshake accepts the verify token of any tenant with the channel. A delivery whose signature is valid
/// for no tenant with the channel is rejected (401) before it is parsed. It is then split by recipient and accepted only
/// when its signature is valid for the Meta app secret of every tenant it is routed to, otherwise it is rejected as a
/// whole (401) and nothing is stored. Recipients of no tenant are skipped, with one warning per delivery. The literal
/// <c>meta</c> segment wins over <c>{tenantId}</c>, and <c>meta</c> is a reserved tenant id.
/// </summary>
[ApiController]
[Route("webhooks/meta")]
[AllowAnonymous]
[Tags("Webhooks")]
// The 403 and 404 of the handshake have no body.
[ProducesErrorResponseType(typeof(void))]
public sealed class MetaWebhooksController(
    TenantSettings tenants,
    ITenantContext tenantContext,
    IOptionsMonitor<MetaOptions> meta,
    ILogger<MetaWebhooksController> logger) : ControllerBase
{
    private const string SignatureHeader = "X-Hub-Signature-256";

    [HttpGet("whatsapp")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/plain")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IResult VerifyWhatsApp([FromServices] IOptionsMonitor<WhatsAppOptions> channel) => Verify(Enabled(channel, o => o.IsEnabled));

    [HttpPost("whatsapp")]
    public Task<IResult> WhatsApp([FromServices] IOptionsMonitor<WhatsAppOptions> channel, [FromServices] WhatsAppWebhookProcessor processor, CancellationToken ct) =>
        DeliverAsync(Enabled(channel, o => o.IsEnabled), t => channel.Get(t.Id).PhoneNumberId, MetaWebhookRouter.SplitWhatsApp, processor.ProcessAsync, ct);

    [HttpGet("instagram")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "text/plain")]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IResult VerifyInstagram([FromServices] IOptionsMonitor<InstagramOptions> channel) => Verify(Enabled(channel, o => o.IsEnabled));

    [HttpPost("instagram")]
    public Task<IResult> Instagram([FromServices] IOptionsMonitor<InstagramOptions> channel, [FromServices] InstagramWebhookProcessor processor, CancellationToken ct) =>
        DeliverAsync(Enabled(channel, o => o.IsEnabled), t => channel.Get(t.Id).AccountId, MetaWebhookRouter.SplitInstagram, processor.ProcessAsync, ct);

    private List<TenantInfo> Enabled<TOptions>(IOptionsMonitor<TOptions> channel, Func<TOptions, bool> isEnabled) =>
        tenants.All.Where(t => isEnabled(channel.Get(t.Id))).ToList();

    private IResult Verify(List<TenantInfo> enabled)
    {
        if (enabled.Count == 0)
        {
            return Results.NotFound();
        }
        var query = Request.Query;
        return query["hub.mode"] == "subscribe" && enabled.Any(t => WebhookSignature.SecretMatches(query["hub.verify_token"], meta.Get(t.Id).VerifyToken))
            ? Results.Text(query["hub.challenge"].ToString(), "text/plain")
            : Results.StatusCode(StatusCodes.Status403Forbidden);
    }

    private async Task<IResult> DeliverAsync(
        List<TenantInfo> enabled,
        Func<TenantInfo, string> recipientOf,
        Func<JsonElement, IReadOnlyList<MetaWebhookPart>> split,
        Func<JsonElement, string, CancellationToken, Task> process,
        CancellationToken ct)
    {
        if (enabled.Count == 0)
        {
            return Results.NotFound();
        }

        // Signature first: an unsigned call is rejected before parsing, so it learns nothing about our recipient ids.
        var body = await WebhookBody.ReadAsync(Request, ct);
        var signature = Request.Headers[SignatureHeader].ToString();
        bool SignedFor(TenantInfo tenant) => WebhookSignature.IsValid(body, signature, meta.Get(tenant.Id).AppSecret, prefix: "sha256=");
        if (!enabled.Exists(SignedFor))
        {
            return Results.Unauthorized();
        }

        using var document = WebhookBody.ParseObject(body);
        if (document is null)
        {
            return Results.BadRequest();
        }

        var routed = new List<(TenantInfo Tenant, MetaWebhookPart Part)>();
        var unknown = new List<string>();
        foreach (var part in split(document.RootElement))
        {
            if (enabled.Find(t => recipientOf(t) == part.RecipientId) is { } tenant)
            {
                routed.Add((tenant, part));
            }
            else
            {
                unknown.Add(part.RecipientId);
            }
        }
        if (unknown.Count > 0)
        {
            logger.LogWarning("Meta webhook {Path} with {Count} unknown recipients ignored (first: {Recipient})",
                Request.Path, unknown.Count, MetaWebhookRouter.Mask(unknown[0]));
        }

        if (!routed.TrueForAll(r => SignedFor(r.Tenant)))
        {
            return Results.Unauthorized();
        }

        foreach (var (tenant, part) in routed)
        {
            using var entered = tenantContext.Enter(tenant);
            using var partDocument = JsonDocument.Parse(part.Json);
            await process(partDocument.RootElement, part.Json, ct);
        }
        return Results.Ok();
    }
}
