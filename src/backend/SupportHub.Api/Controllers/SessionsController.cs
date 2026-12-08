using System.Security.Claims;
using Mapster;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Auth;
using SupportHub.Common.Dtos;

namespace SupportHub.Api.Controllers;

/// <summary>Active sign-in sessions and their revocation, for SuperAdmins (AUTH-027).</summary>
[ApiController]
[Route("api/auth/sessions")]
[Authorize(Policy = AuthPolicies.SuperAdmin)]
[Tags("Auth")]
public sealed class SessionsController(SessionService sessions) : ControllerBase
{
    [HttpGet]
    public async Task<Ok<List<SessionDto>>> List(CancellationToken ct) =>
        TypedResults.Ok((await sessions.ListActiveAsync(ct)).Adapt<List<SessionDto>>());

    [HttpDelete("{id}")]
    public async Task<Results<NoContent, NotFound>> Revoke(string id, CancellationToken ct) =>
        await sessions.RevokeAsync(id, RevokedBy, ct) ? TypedResults.NoContent() : TypedResults.NotFound();

    /// <summary>Every session of one user. The email travels in the body, never in the URL (it would land in logs).</summary>
    [HttpPost("revoke-user")]
    public async Task<Results<Ok<RevokedSessionsDto>, ProblemHttpResult>> RevokeUser(RevokeUserSessionsRequest request, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(request.Email)
            ? TypedResults.Problem("The email is required.", statusCode: StatusCodes.Status400BadRequest)
            : TypedResults.Ok(new RevokedSessionsDto(await sessions.RevokeUserAsync(request.Email, RevokedBy, ct)));

    private string RevokedBy => User.FindFirstValue(ClaimTypes.Email) ?? "service";
}
