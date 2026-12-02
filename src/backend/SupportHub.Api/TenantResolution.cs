using System.Diagnostics;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;

namespace SupportHub.Api;

/// <summary>
/// The one tenant mechanism for controllers and the SignalR hub alike: for routes with a <c>{tenantId}</c> value, unknown
/// tenants get a 404 problem before the action runs or the body is read; known ones become the current tenant for the
/// rest of the request (including its SignalR connection).
/// </summary>
internal static class TenantResolution
{
    public const string RouteValue = "tenantId";

    /// <summary>After <c>UseRouting</c>, so the route values are known.</summary>
    public static IApplicationBuilder UseTenantResolution(this IApplicationBuilder app) =>
        app.Use(async (http, next) =>
        {
            if (http.GetRouteValue(RouteValue) is not string id)
            {
                await next(http);
                return;
            }
            if (http.RequestServices.GetRequiredService<TenantSettings>().Find(id) is not { } tenant)
            {
                await Results.Problem($"Unknown tenant '{id}'.", statusCode: StatusCodes.Status404NotFound).ExecuteAsync(http);
                return;
            }

            using var entered = http.RequestServices.GetRequiredService<ITenantContext>().Enter(tenant);
            Activity.Current?.SetTag("supporthub.tenant", tenant.Id);
            await next(http);
        });
}
