using Microsoft.AspNetCore.Authentication;

namespace SupportHub.Auth;

public sealed class BearerTokenOptions : AuthenticationSchemeOptions
{
    /// <summary><c>Auth:ServiceToken</c> (AUTH-026); empty disables it.</summary>
    public string ServiceToken { get; set; } = "";
}
