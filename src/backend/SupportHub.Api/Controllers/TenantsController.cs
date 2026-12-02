using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using SupportHub.Common.Dtos;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer.Tenancy;

namespace SupportHub.Api.Controllers;

/// <summary>The tenant list and icons; only configured tenants are served, whatever the catalog holds.</summary>
[ApiController]
[Route("api/tenants")]
[Tags("Tenants")]
public sealed class TenantsController(TenantSettings settings, TenantCatalog catalog) : ControllerBase
{
    private const int MaxIconBytes = 16 * 1024;

    [HttpGet]
    public async Task<Ok<List<TenantDto>>> List(CancellationToken ct)
    {
        var documents = (await catalog.ListAsync(ct)).ToDictionary(d => d.Id, StringComparer.Ordinal);
        return TypedResults.Ok(settings.All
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
        if (settings.Find(id) is not { } tenant)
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

    private static string IconUrl(string id) => $"/api/tenants/{id}/icon";
}
