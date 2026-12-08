using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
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
