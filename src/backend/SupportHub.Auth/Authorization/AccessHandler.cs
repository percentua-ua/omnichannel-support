using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;

namespace SupportHub.Auth;

/// <summary>
/// Decides every requirement from the configured users (AUTH-012, AUTH-022), looked up on each request. The service token
/// passes nothing outside the endpoints marked <see cref="AllowServiceTokenAttribute"/> (AUTH-026).
/// </summary>
internal sealed class AccessHandler(AuthSettings settings) : IAuthorizationHandler
{
    public const string TenantRouteValue = "tenantId";

    public Task HandleAsync(AuthorizationHandlerContext context)
    {
        if (settings.Resolve(context.User) is not { } access)
        {
            return Task.CompletedTask;
        }
        if (context.User.HasClaim(c => c.Type == AuthSchemes.ServiceClaim) && !AllowsServiceToken(context.Resource))
        {
            return Task.CompletedTask;
        }
        foreach (var requirement in context.PendingRequirements.ToList())
        {
            var allowed = requirement switch
            {
                SignedInRequirement => true,
                SuperAdminRequirement => access.IsSuperAdmin,
                TenantRoleRequirement tenantRole => TenantOf(context.Resource) is { } tenantId && access.Has(tenantId, tenantRole.MinimumRole),
                _ => false
            };
            if (allowed)
            {
                context.Succeed(requirement);
            }
        }
        return Task.CompletedTask;
    }

    private static string? TenantOf(object? resource) => HttpContextOf(resource)?.GetRouteValue(TenantRouteValue) as string;

    // Hub invocations never allow it: only HTTP endpoints carry the marker.
    private static bool AllowsServiceToken(object? resource) =>
        resource is HttpContext http && http.GetEndpoint()?.Metadata.GetMetadata<AllowServiceTokenAttribute>() is not null;

    private static HttpContext? HttpContextOf(object? resource) => resource switch
    {
        HttpContext context => context,
        HubInvocationContext invocation => invocation.Context.GetHttpContext(),
        _ => null
    };
}
