using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Common.Observability;
using SupportHub.Core.Ai;
using SupportHub.Core.Integrations;
using SupportHub.Core.Knowledge;

namespace SupportHub.Api.Controllers;

[ApiController]
[Tags("System")]
public sealed class SystemController : ControllerBase
{
    [HttpGet("health")]
    [AllowAnonymous]
    public Ok<HealthDto> Health() => TypedResults.Ok(new HealthDto("ok"));

    // NFR-010: readiness: 200 when every dependency check passes, otherwise 503. Names and statuses only, no errors.
    [HttpGet("health/ready")]
    [AllowAnonymous]
    [ProducesResponseType<ReadinessDto>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ReadinessDto>(StatusCodes.Status503ServiceUnavailable, "application/json")]
    public async Task<JsonHttpResult<ReadinessDto>> Ready([FromServices] HealthCheckService health, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(check => check.Tags.Contains(HealthCheckTags.Ready), cancellationToken);
        var body = new ReadinessDto(
            report.Status.ToString(),
            [.. report.Entries.Select(e => new HealthCheckEntryDto(e.Key, e.Value.Status.ToString()))]);
        return TypedResults.Json(body, statusCode: report.Status == HealthStatus.Unhealthy
            ? StatusCodes.Status503ServiceUnavailable
            : StatusCodes.Status200OK);
    }

    // The channels and knowledge sources the tenant in the route has configured.
    [HttpGet("api/t/{tenantId}/system/status")]
    [Authorize(Policy = AuthPolicies.TenantOperator)]
    public Ok<SystemStatusDto> GetStatus(
        [FromServices] IEnumerable<IChannelAdapter> channels,
        [FromServices] IEnumerable<IKnowledgeSource> sources,
        [FromServices] IOptions<AnthropicOptions> anthropic,
        [FromServices] IEmbeddingClient embedder) => TypedResults.Ok(new SystemStatusDto(
        [.. channels.Where(c => c.IsEnabled).Select(c => c.Channel)],
        new AiStatusDto(anthropic.Value.IsEnabled, anthropic.Value.Model, anthropic.Value.FastModel),
        new EmbeddingsStatusDto(embedder.IsEnabled, embedder.Model),
        [.. sources.Where(s => s.IsEnabled).Select(s => s.Name)]));
}
