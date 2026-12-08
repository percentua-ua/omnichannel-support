namespace SupportHub.Auth;

/// <summary>The <c>Auth</c> section (AUTH-010); see specs/capabilities/auth/spec.md for every key.</summary>
public sealed class AuthOptions
{
    public AuthGoogleOptions Google { get; set; } = new();
    public string ServiceToken { get; set; } = "";
    public string Database { get; set; } = "supporthub_auth";
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(15);
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(7);
    public List<string> SuperAdmins { get; set; } = [];
    public List<AuthUserOptions> Users { get; set; } = [];
}
