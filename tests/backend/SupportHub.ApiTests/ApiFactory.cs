using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using SupportHub.Auth;
using SupportHub.DataLayer.Repositories;

namespace SupportHub.ApiTests;

/// <summary>
/// The API without background workers. MongoDB is never contacted, so only endpoints that answer before touching
/// the database (routing, validation, auth checks) are tested here; everything else belongs in integration tests.
/// The tenants are <c>perfume</c> and <c>bags</c> from appsettings.yaml, with their files found in the repository.
/// Sessions live in memory; clients from <see cref="WebApplicationFactory{TEntryPoint}.CreateClient()"/> carry a real
/// access token of <see cref="SuperAdmin"/>, checked by the real bearer handler.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string SuperAdmin = "admin@example.test";

    /// <summary>Operator of <c>perfume</c> only.</summary>
    public const string PerfumeOperator = "operator@example.test";

    /// <summary>TenantAdmin of <c>bags</c>, Operator of <c>perfume</c>.</summary>
    public const string BagsAdmin = "manager@example.test";

    private static readonly string Samples = Path.Combine(FindRepositoryRoot(), "samples");

    public IReadOnlyDictionary<string, string?> Settings { get; init; } = new Dictionary<string, string?>();

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    internal InMemoryAuthSessionRepository Sessions { get; } = new();

    /// <summary>A session for <paramref name="email"/> as Google sign-in would start it.</summary>
    public Task<IssuedTokens> SignInAsync(string email) =>
        Services.GetRequiredService<SessionService>().StartAsync(email, "Test user", "tests", CancellationToken.None);

    /// <summary>A client with an access token of <paramref name="email"/>, or none for null.</summary>
    public async Task<HttpClient> ClientAsAsync(string? email)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = email is null ? null : new AuthenticationHeaderValue("Bearer", (await SignInAsync(email)).AccessToken);
        return client;
    }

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
        // Invented users at high indexes, so they never merge with the entries of appsettings.yaml.
        builder.UseSetting("Auth:SuperAdmins:100", SuperAdmin);
        builder.UseSetting("Auth:Users:100:Email", PerfumeOperator);
        builder.UseSetting("Auth:Users:100:Tenants:perfume", "Operator");
        builder.UseSetting("Auth:Users:101:Email", BagsAdmin);
        builder.UseSetting("Auth:Users:101:Tenants:bags", "TenantAdmin");
        builder.UseSetting("Auth:Users:101:Tenants:perfume", "Operator");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<IAuthSessionRepository>();
            services.AddSingleton<IAuthSessionRepository>(Sessions);
            // Only the sessions run on the fake clock (token expiry); everything else keeps the real time.
            services.RemoveAll<SessionService>();
            services.AddSingleton(sp => ActivatorUtilities.CreateInstance<SessionService>(sp, (TimeProvider)Clock));
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", SignInAsync(SuperAdmin).GetAwaiter().GetResult().AccessToken);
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
