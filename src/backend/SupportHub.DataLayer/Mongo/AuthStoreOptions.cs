namespace SupportHub.DataLayer.Mongo;

/// <summary>Where the sign-in sessions live: one database shared by all tenants.</summary>
public sealed class AuthStoreOptions
{
    public const string SectionName = "Auth";
    public const string DefaultDatabase = "supporthub_auth";

    public string Database { get; set; } = DefaultDatabase;
}
