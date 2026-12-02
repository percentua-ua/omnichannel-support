using System.Security;
using System.Text;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using SupportHub.Common.Tenancy;
using SupportHub.DataLayer.Mongo;

namespace SupportHub.DataLayer.Tenancy;

/// <summary>A tenant's display data in <c>supporthub_system.tenants</c>, editable in MongoDB.</summary>
public sealed class TenantDocument
{
    [BsonId]
    public string Id { get; set; } = default!;

    public string Name { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>SVG markup; served only as an image, with a restrictive CSP.</summary>
    public string Icon { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Display name, description and icon per tenant; which tenants exist is decided by configuration only.</summary>
public sealed class TenantCatalog(MongoContext context, TimeProvider clock)
{
    private const string CollectionName = "tenants";

    private IMongoCollection<TenantDocument> Tenants => context.System.GetCollection<TenantDocument>(CollectionName);

    /// <summary>
    /// Inserts a document for every tenant that has none and never updates one, so edits in MongoDB win. Instances starting
    /// together may race; the loser's duplicate-key error is ignored.
    /// </summary>
    public async Task SeedAsync(IEnumerable<TenantInfo> tenants, CancellationToken cancellationToken)
    {
        foreach (var tenant in tenants)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var document = new TenantDocument
            {
                Id = tenant.Id,
                Name = tenant.Name,
                Description = tenant.Description,
                Icon = tenant.IconSvg ?? Monogram(tenant.Id, tenant.Name),
                CreatedAt = now,
                UpdatedAt = now
            };
            try
            {
                await Tenants.InsertOneAsync(document, cancellationToken: cancellationToken);
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                // Already seeded: later edits in MongoDB win.
            }
        }
    }

    /// <summary>Read on every call, so edits show without a restart.</summary>
    public Task<List<TenantDocument>> ListAsync(CancellationToken cancellationToken) =>
        Tenants.Find(_ => true).ToListAsync(cancellationToken);

    public async Task<string?> GetIconAsync(string id, CancellationToken cancellationToken) =>
        await Tenants.Find(t => t.Id == id).Project(t => t.Icon).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// A 64 x 64 SVG with the initials of the first two words of <paramref name="name"/>, white on a rounded square
    /// whose colour comes only from <paramref name="id"/> (FNV-1a hash → hue).
    /// </summary>
    public static string Monogram(string id, string name)
    {
        var initials = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(2).Select(word => char.ToUpperInvariant(word[0])));
        var hash = 2166136261u;
        foreach (var b in Encoding.UTF8.GetBytes(id))
        {
            hash = unchecked((hash ^ b) * 16777619u);
        }
        return $"""<svg xmlns="http://www.w3.org/2000/svg" width="64" height="64" viewBox="0 0 64 64"><rect width="64" height="64" rx="14" fill="hsl({hash % 360}, 45%, 40%)"/><text x="32" y="41" font-family="sans-serif" font-size="24" font-weight="600" fill="#fff" text-anchor="middle">{SecurityElement.Escape(initials)}</text></svg>""";
    }
}
