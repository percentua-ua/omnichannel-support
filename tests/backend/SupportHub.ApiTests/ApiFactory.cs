using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace SupportHub.ApiTests;

/// <summary>
/// The API without background workers. MongoDB is never contacted, so only endpoints that answer before touching
/// the database (routing, validation, auth checks) are tested here; everything else belongs in integration tests.
/// The tenants are <c>perfume</c> and <c>bags</c> from appsettings.yaml, with their files found in the repository.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private static readonly string Samples = Path.Combine(FindRepositoryRoot(), "samples");

    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Mongo:ConnectionString", "mongodb://localhost:1/?serverSelectionTimeoutMS=100");
        foreach (var (tenant, folder) in new[] { ("perfume", "perfume-shop"), ("bags", "bags-shop") })
        {
            builder.UseSetting($"Tenants:{tenant}:IconFile", Path.Combine(Samples, folder, "icon.svg"));
            builder.UseSetting($"Tenants:{tenant}:Assistant:PromptsFile", Path.Combine(Samples, folder, "prompts.yaml"));
        }
        builder.UseSetting("Tenants:perfume:MarkdownKnowledge:Path", Path.Combine(Samples, "perfume-shop", "knowledge"));
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SupportHub.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }
}
