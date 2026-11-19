using Microsoft.Extensions.Options;
using MongoDB.Bson;
using SupportHub.Infrastructure.Channels.Simulator;
using SupportHub.Infrastructure.Inbox;

namespace SupportHub.Api.Endpoints;

public sealed record SimulatedMessageRequest(string CustomerName, string Text, string? ChatId);

internal static class SimulatorEndpoints
{
    /// <summary>Lets you play the customer: the message goes through the same ingest → draft → approve flow as Telegram.</summary>
    public static IEndpointRouteBuilder MapSimulatorEndpoints(this IEndpointRouteBuilder app)
    {
        if (!app.ServiceProvider.GetRequiredService<IOptions<SimulatorOptions>>().Value.Enabled)
        {
            return app;
        }

        app.MapPost("/api/simulator/messages", async (
            SimulatedMessageRequest request,
            InboxIngestService ingest,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return Results.Problem("Text must not be empty.", statusCode: StatusCodes.Status400BadRequest);
            }

            var inbound = SimulatorMessages.Create(request.CustomerName, request.Text, request.ChatId, clock.GetUtcNow().UtcDateTime);
            var raw = new BsonDocument
            {
                ["customerName"] = request.CustomerName ?? "",
                ["chatId"] = inbound.ExternalChatId,
                ["text"] = request.Text
            };
            await ingest.IngestAsync(inbound, raw, ct);
            return Results.Accepted(value: new { chatId = inbound.ExternalChatId, messageId = inbound.ExternalMessageId });
        }).WithTags("Simulator");

        return app;
    }
}
