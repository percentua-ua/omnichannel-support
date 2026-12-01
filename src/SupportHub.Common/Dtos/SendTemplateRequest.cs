namespace SupportHub.Common.Dtos;

public sealed record SendTemplateRequest(string Name, string Language, IReadOnlyList<string>? Parameters);
