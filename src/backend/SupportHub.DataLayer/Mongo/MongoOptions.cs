using System.ComponentModel.DataAnnotations;

namespace SupportHub.DataLayer.Mongo;

public sealed class MongoOptions
{
    public const string SectionName = "Mongo";

    [Required]
    public string ConnectionString { get; set; } = "";
}
