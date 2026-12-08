using System.Security.Claims;
using Microsoft.Extensions.Configuration;
using SupportHub.Common.Enums;
using SupportHub.Core.Tenancy;

namespace SupportHub.Auth;

/// <summary>
/// The users and their roles from the <c>Auth</c> section (AUTH-010). Loaded and validated once, before the container is
/// built, like the tenants; roles are looked up here on every request, never stored in a token.
/// </summary>
public sealed class AuthSettings
{
    public const string SectionName = "Auth";

    private readonly Dictionary<string, UserAccess> _users;

    private AuthSettings(AuthOptions options, Dictionary<string, UserAccess> users, UserAccess service)
    {
        Options = options;
        _users = users;
        ServiceAccess = service;
    }

    /// <summary>No users: for build-time OpenAPI generation, which runs without configuration.</summary>
    public static AuthSettings None { get; } =
        new(new AuthOptions(), new(StringComparer.OrdinalIgnoreCase), new UserAccess("service", false, new Dictionary<string, TenantRole>()));

    public AuthOptions Options { get; }

    public TimeSpan AccessTokenLifetime => Options.AccessTokenLifetime;

    public TimeSpan RefreshTokenLifetime => Options.RefreshTokenLifetime;

    /// <summary>
    /// The service-token principal (AUTH-026): TenantAdmin of every tenant, but only on endpoints marked
    /// <see cref="AllowServiceTokenAttribute"/>; <see cref="AccessHandler"/> refuses it everywhere else.
    /// </summary>
    public UserAccess ServiceAccess { get; }

    public int UserCount => _users.Count;

    /// <summary>Case-insensitive.</summary>
    public UserAccess? Find(string? email) => string.IsNullOrWhiteSpace(email) ? null : _users.GetValueOrDefault(email.Trim());

    /// <summary>The access of a signed-in principal, or null when it is anonymous or not a configured user.</summary>
    public UserAccess? Resolve(ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }
        return user.HasClaim(c => c.Type == AuthSchemes.ServiceClaim) ? ServiceAccess : Find(user.FindFirstValue(ClaimTypes.Email));
    }

    /// <exception cref="InvalidOperationException">A value the binder cannot convert, or every validation problem in one message (AUTH-011).</exception>
    public static AuthSettings Load(IConfiguration configuration, TenantSettings tenants)
    {
        var options = configuration.GetSection(SectionName).Get<AuthOptions>(binder => binder.ErrorOnUnknownConfiguration = true) ?? new AuthOptions();
        var errors = AuthOptionsValidator.Validate(options, tenants);
        if (errors.Count > 0)
        {
            throw new InvalidOperationException("Invalid Auth configuration:" + string.Concat(errors.Select(e => $"{Environment.NewLine}- {e}")));
        }

        var allTenants = tenants.All.ToDictionary(t => t.Id, _ => TenantRole.TenantAdmin, StringComparer.Ordinal);
        var users = options.SuperAdmins.Select(email => new UserAccess(email.Trim(), true, allTenants))
            .Concat(options.Users.Select(u => new UserAccess(u.Email.Trim(), false, u.Tenants)))
            .ToDictionary(u => u.Email, StringComparer.OrdinalIgnoreCase);
        return new AuthSettings(options, users, new UserAccess("service", false, allTenants));
    }
}
