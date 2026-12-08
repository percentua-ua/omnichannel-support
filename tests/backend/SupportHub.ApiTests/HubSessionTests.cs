using System.Net.WebSockets;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SupportHub.Api.Realtime;
using SupportHub.Auth;

namespace SupportHub.ApiTests;

/// <summary>AUTH-028: hub connections end with their session.</summary>
public sealed class HubSessionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HubSessionMonitor Monitor(ApiFactory app) => ActivatorUtilities.CreateInstance<HubSessionMonitor>(app.Services);

    [Fact]
    [Trait("Req", "AUTH-028")]
    public async Task Only_the_connections_of_sessions_that_ended_are_closed()
    {
        await using var app = new ApiFactory();
        var kept = await app.SignInAsync(ApiFactory.PerfumeOperator);
        var revoked = await app.SignInAsync(ApiFactory.BagsAdmin);
        var sessions = app.Services.GetRequiredService<SessionService>();
        var keptId = (await sessions.ValidateAccessTokenAsync(kept.AccessToken, Ct))!.Id;
        var revokedId = (await sessions.ValidateAccessTokenAsync(revoked.AccessToken, Ct))!.Id;
        var registry = app.Services.GetRequiredService<HubSessionRegistry>();
        var keptConnection = new FakeHubConnection("c1");
        var revokedConnections = new[] { new FakeHubConnection("c2"), new FakeHubConnection("c3") };
        registry.Add(keptId, keptConnection);
        foreach (var connection in revokedConnections)
        {
            registry.Add(revokedId, connection);
        }
        await sessions.RevokeAsync(revokedId, ApiFactory.SuperAdmin, Ct);

        Assert.Equal(2, await Monitor(app).CloseInactiveAsync(Ct));

        Assert.All(revokedConnections, c => Assert.True(c.Aborted));
        Assert.False(keptConnection.Aborted);
        Assert.Equal(["c1"], registry.Snapshot().Select(c => c.Context.ConnectionId));
    }

    [Fact]
    [Trait("Req", "AUTH-028")]
    public async Task A_revocation_on_this_instance_closes_the_connection_without_waiting_for_the_periodic_check()
    {
        await using var app = new ApiFactory();
        var tokens = await app.SignInAsync(ApiFactory.PerfumeOperator);
        var sessions = app.Services.GetRequiredService<SessionService>();
        var sessionId = (await sessions.ValidateAccessTokenAsync(tokens.AccessToken, Ct))!.Id;
        var connection = new FakeHubConnection("c1");
        app.Services.GetRequiredService<HubSessionRegistry>().Add(sessionId, connection);
        IHostedService monitor = Monitor(app);
        await monitor.StartAsync(Ct);
        try
        {
            await sessions.RevokeUserAsync(ApiFactory.PerfumeOperator, ApiFactory.SuperAdmin, Ct);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            timeout.CancelAfter(HubSessionMonitor.CheckInterval / 3);
            while (!connection.Aborted)
            {
                await Task.Delay(20, timeout.Token);
            }
        }
        finally
        {
            await monitor.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    [Trait("Req", "AUTH-028")]
    public async Task An_open_hub_websocket_is_closed_once_its_session_is_revoked()
    {
        await using var app = new ApiFactory();
        var tokens = await app.SignInAsync(ApiFactory.PerfumeOperator);
        var socketClient = app.Server.CreateWebSocketClient();
        using var socket = await socketClient.ConnectAsync(
            new Uri($"ws://localhost/hubs/t/perfume/inbox?access_token={Uri.EscapeDataString(tokens.AccessToken)}"), Ct);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"), WebSocketMessageType.Text, true, Ct);
        var buffer = new byte[4096];
        var handshake = await socket.ReceiveAsync(buffer, Ct);
        Assert.Equal("{}\u001e", Encoding.UTF8.GetString(buffer, 0, handshake.Count));
        var registry = app.Services.GetRequiredService<HubSessionRegistry>();
        // SignalR answers the handshake before it runs OnConnectedAsync, which registers the connection.
        using (var registered = CancellationTokenSource.CreateLinkedTokenSource(Ct))
        {
            registered.CancelAfter(TimeSpan.FromSeconds(10));
            while (registry.Snapshot().Count == 0)
            {
                await Task.Delay(20, registered.Token);
            }
        }
        Assert.Single(registry.Snapshot());

        await app.Services.GetRequiredService<SessionService>().LogoutAsync(tokens.RefreshToken, Ct);
        await Monitor(app).CloseInactiveAsync(Ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        WebSocketReceiveResult received;
        do
        {
            received = await socket.ReceiveAsync(buffer, timeout.Token);
        }
        while (received.MessageType != WebSocketMessageType.Close);
        Assert.Empty(registry.Snapshot());
    }
}
