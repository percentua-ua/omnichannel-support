using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Common.Dtos;

namespace SupportHub.Auth;

[ApiController]
[Authorize(Policy = AuthPolicies.SignedIn)]
[Tags("Auth")]
public sealed class MeController(AuthSettings settings) : ControllerBase
{
    /// <summary>AUTH-024: who is signed in and their effective role per tenant.</summary>
    [HttpGet("api/me")]
    public Ok<MeDto> Get()
    {
        var access = settings.Resolve(User)!;
        return TypedResults.Ok(new MeDto(
            access.Email,
            User.Identity?.Name ?? access.Email,
            access.IsSuperAdmin,
            [.. access.Tenants.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => new TenantAccessDto(t.Key, t.Value))]));
    }
}
