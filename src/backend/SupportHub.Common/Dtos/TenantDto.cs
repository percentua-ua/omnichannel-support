namespace SupportHub.Common.Dtos;

/// <summary>A tenant in the picker and header. <see cref="IconUrl"/> must only be shown as an image: the SVG is editable in MongoDB.</summary>
public sealed record TenantDto(string Id, string Name, string Description, string IconUrl);
