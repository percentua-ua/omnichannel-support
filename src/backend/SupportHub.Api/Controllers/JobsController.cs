using Microsoft.AspNetCore.Authorization;
using Mapster;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Jobs;

namespace SupportHub.Api.Controllers;

[ApiController]
[Route("api/t/{tenantId}/jobs")]
[Authorize(Policy = AuthPolicies.TenantOperator)]
[Tags("Jobs")]
public sealed class JobsController(JobQueue queue) : ControllerBase
{
    [HttpGet]
    public async Task<Ok<List<JobDto>>> List(JobStatus? status, int? limit, CancellationToken ct) =>
        TypedResults.Ok((await queue.ListAsync(status, Math.Clamp(limit ?? 50, 1, 200), ct)).Adapt<List<JobDto>>());

    [HttpPost("{id:objectId}/retry")]
    [Authorize(Policy = AuthPolicies.TenantAdmin)]
    public async Task<Results<Accepted, ProblemHttpResult>> Retry(string id, CancellationToken ct) =>
        await queue.RetryDeadAsync(id, ct)
            ? TypedResults.Accepted((string?)null)
            : TypedResults.Problem("Only dead jobs can be retried.", statusCode: StatusCodes.Status409Conflict);
}
