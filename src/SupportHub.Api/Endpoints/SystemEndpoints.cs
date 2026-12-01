using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SupportHub.Api.Mapping;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Ai;
using SupportHub.Core.Integrations;
using SupportHub.Core.Jobs;
using SupportHub.Core.Knowledge;
using SupportHub.Integrations.Telegram;

namespace SupportHub.Api.Endpoints;

internal static class SystemEndpoints
{
    public static IEndpointRouteBuilder MapSystemEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/system/status", (
            IEnumerable<IChannelAdapter> channels,
            IEnumerable<IKnowledgeSource> sources,
            IOptions<TelegramOptions> telegram,
            IOptions<AnthropicOptions> anthropic,
            IEmbeddingClient embedder) => TypedResults.Ok(new SystemStatusDto(
                [.. channels.Select(c => c.Channel)],
                telegram.Value.IsEnabled ? telegram.Value.Mode.ToString() : null,
                new AiStatusDto(anthropic.Value.IsEnabled, anthropic.Value.Model, anthropic.Value.FastModel),
                new EmbeddingsStatusDto(embedder.IsEnabled, embedder.Model),
                [.. sources.Select(s => s.Name)])))
            .WithTags("System");

        var jobs = app.MapGroup("/api/jobs").WithTags("Jobs");

        jobs.MapGet("/", async (JobStatus? status, int? limit, JobQueue queue, CancellationToken ct) =>
            TypedResults.Ok((await queue.ListAsync(status, Math.Clamp(limit ?? 50, 1, 200), ct)).Select(j => j.ToDto()).ToList()));

        jobs.MapPost("/{id:objectId}/retry", async Task<Results<Accepted, ProblemHttpResult>> (string id, JobQueue queue, CancellationToken ct) =>
            await queue.RetryDeadAsync(id, ct)
                ? TypedResults.Accepted((string?)null)
                : TypedResults.Problem("Only dead jobs can be retried.", statusCode: StatusCodes.Status409Conflict));

        return app;
    }
}
