using Microsoft.AspNetCore.Authorization;

namespace SupportHub.Auth;

/// <summary>A configured user (or the service token).</summary>
public sealed class SignedInRequirement : IAuthorizationRequirement;
