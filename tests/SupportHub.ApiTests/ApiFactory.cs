using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace SupportHub.ApiTests;

/// <summary>
/// The API without background workers. MongoDB is never contacted, so only endpoints that answer before touching
/// the database (routing, validation, auth checks) are tested here; everything else belongs in integration tests.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Mongo:ConnectionString", "mongodb://localhost:1/?serverSelectionTimeoutMS=100");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureTestServices(services => services.RemoveAll<IHostedService>());
    }
}
