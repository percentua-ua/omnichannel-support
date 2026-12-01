namespace SupportHub.Common.Dtos;

public sealed record SimulatedMessageRequest(string CustomerName, string Text, string? ChatId);
