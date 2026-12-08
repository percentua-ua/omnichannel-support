using SupportHub.Core.Tenancy;

namespace SupportHub.Auth;

/// <summary>AUTH-011: every problem of a bound <see cref="AuthOptions"/>, so startup can report them together.</summary>
internal static class AuthOptionsValidator
{
    public static List<string> Validate(AuthOptions options, TenantSettings tenants)
    {
        var errors = new List<string>();
        var emails = options.SuperAdmins.Concat(options.Users.Select(u => u.Email)).Select(e => e.Trim()).ToList();
        errors.AddRange(emails.Where(e => e.Length == 0 || !e.Contains('@', StringComparison.Ordinal)).Select(e => $"'{e}' is not an email address"));
        errors.AddRange(emails.GroupBy(e => e, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => $"'{g.Key}' is configured more than once"));
        foreach (var user in options.Users)
        {
            errors.AddRange(user.Tenants.Keys.Where(id => tenants.Find(id) is null).Select(id => $"{user.Email}: unknown tenant '{id}'"));
            if (user.Tenants.Count == 0)
            {
                errors.Add($"{user.Email}: no tenants");
            }
        }
        if (options.AccessTokenLifetime <= TimeSpan.Zero || options.RefreshTokenLifetime <= options.AccessTokenLifetime)
        {
            errors.Add("AccessTokenLifetime must be positive and RefreshTokenLifetime longer than it");
        }
        return errors;
    }
}
