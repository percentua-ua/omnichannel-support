using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using SupportHub.Core.Channels;
using SupportHub.Core.Domain;
using SupportHub.Core.Knowledge;
using SupportHub.Infrastructure.Ai;
using SupportHub.Infrastructure.Channels.Telegram;
using SupportHub.Infrastructure.Jobs;
using SupportHub.Infrastructure.Knowledge;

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
            IOptions<VoyageOptions> voyage) => TypedResults.Ok(new SystemStatusDto(
                [.. channels.Select(c => c.Channel)],
                telegram.Value.IsEnabled ? telegram.Value.Mode.ToString() : null,
                new AiStatusDto(anthropic.Value.IsEnabled, anthropic.Value.Model, anthropic.Value.FastModel),
                new EmbeddingsStatusDto(voyage.Value.IsEnabled, voyage.Value.EmbeddingModel),
                [.. sources.Select(s => s.Name)])))
            .WithTags("System");

        var jobs = app.MapGroup("/api/jobs").WithTags("Jobs");

        jobs.MapGet("/", async (JobStatus? status, int? limit, JobQueue queue, CancellationToken ct) =>
            TypedResults.Ok(await queue.ListAsync(status, Math.Clamp(limit ?? 50, 1, 200), ct)));

        jobs.MapPost("/{id:objectId}/retry", async Task<Results<Accepted, ProblemHttpResult>> (string id, JobQueue queue, CancellationToken ct) =>
            await queue.RetryDeadAsync(id, ct)
                ? TypedResults.Accepted((string?)null)
                : TypedResults.Problem("Only dead jobs can be retried.", statusCode: StatusCodes.Status409Conflict));

        return app;
    }
}
