using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Core.Inbox;
using SupportHub.Integrations.Simulator;

namespace SupportHub.Api.Controllers;

/// <summary>
/// Lets you play the customer: the message goes through the same ingest → draft → approve flow as Telegram. 404 unless
/// <c>Simulator:Enabled</c> is set; development only, so not in the OpenAPI document.
/// </summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class SimulatorController(IOptions<SimulatorOptions> options, InboxIngestService ingest, TimeProvider clock) : ControllerBase
{
    [HttpPost("api/t/{tenantId}/simulator/messages")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    public async Task<IResult> Send(SimulatedMessageRequest request, CancellationToken ct)
    {
        if (!options.Value.Enabled)
        {
            return Results.NotFound();
        }
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            return Results.Problem("Text must not be empty.", statusCode: StatusCodes.Status400BadRequest);
        }

        var inbound = SimulatorMessages.Create(request.CustomerName, request.Text, request.ChatId, clock.GetUtcNow().UtcDateTime);
        var raw = JsonSerializer.Serialize(new { customerName = request.CustomerName ?? "", chatId = inbound.ExternalChatId, text = request.Text });
        await ingest.IngestAsync(inbound, raw, ct);
        return Results.Accepted(value: new { chatId = inbound.ExternalChatId, messageId = inbound.ExternalMessageId });
    }
}
