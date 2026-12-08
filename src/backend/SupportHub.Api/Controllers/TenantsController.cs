using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Common.Tenancy;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Tenancy;

namespace SupportHub.Api.Controllers;

/// <summary>The tenant list and icons; only configured tenants the user may access are served, whatever the catalog holds.</summary>
[ApiController]
[Route("api/tenants")]
[Authorize(Policy = AuthPolicies.SignedIn)]
[Tags("Tenants")]
public sealed class TenantsController(TenantSettings settings, TenantCatalog catalog, AuthSettings users) : ControllerBase
{
    private const int MaxIconBytes = 16 * 1024;

    [HttpGet]
    [AllowServiceToken]
    public async Task<Ok<List<TenantDto>>> List(CancellationToken ct)
    {
        var documents = (await catalog.ListAsync(ct)).ToDictionary(d => d.Id, StringComparer.Ordinal);
        return TypedResults.Ok(Accessible(settings.All, users.Resolve(User))
            .OrderBy(t => t.Id, StringComparer.Ordinal)
            .Select(t => documents.GetValueOrDefault(t.Id) is { } document
                ? new TenantDto(t.Id, string.IsNullOrWhiteSpace(document.Name) ? t.Name : document.Name, document.Description ?? "", IconUrl(t.Id))
                : new TenantDto(t.Id, t.Name, t.Description, IconUrl(t.Id)))
            .ToList());
    }

    [HttpGet("{id}/icon")]
    [ProducesResponseType<string>(StatusCodes.Status200OK, "image/svg+xml")]
    public async Task<Results<ContentHttpResult, NotFound>> GetIcon(string id, CancellationToken ct)
    {
        if (settings.Find(id) is not { } tenant || users.Resolve(User)?.RoleIn(id) is null)
        {
            return TypedResults.NotFound();
        }
        var icon = await catalog.GetIconAsync(id, ct);
        if (string.IsNullOrWhiteSpace(icon) || Encoding.UTF8.GetByteCount(icon) > MaxIconBytes)
        {
            icon = TenantCatalog.Monogram(tenant.Id, tenant.Name);
        }
        // The SVG is editable in MongoDB: no scripts or external loads even when opened directly.
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'";
        Response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.Text(icon, "image/svg+xml");
    }

    /// <summary>Only the tenants the user may open (AUTH-023); every tenant for a SuperAdmin.</summary>
    internal static IEnumerable<TenantInfo> Accessible(IEnumerable<TenantInfo> tenants, UserAccess? access) =>
        tenants.Where(t => access?.RoleIn(t.Id) is not null);

    private static string IconUrl(string id) => $"/api/tenants/{id}/icon";
}
