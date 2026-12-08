using Microsoft.AspNetCore.SignalR;

namespace SupportHub.Api.Realtime;

/// <summary>An open hub connection and the sign-in session it was opened with.</summary>
internal sealed record HubSessionConnection(string SessionId, HubCallerContext Context);
