using System.Net;
using SupportHub.Common.Dtos;

namespace SupportHub.ApiTests;

/// <summary>What <c>/auth/refresh</c> answered: status, the access token in the body and the Set-Cookie headers.</summary>
internal sealed record RefreshResponse(HttpStatusCode Status, AccessTokenDto? AccessToken, IReadOnlyList<string> SetCookies);
