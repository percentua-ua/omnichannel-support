using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using SupportHub.Common.Tenancy;
using SupportHub.Core;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer;
using SupportHub.DataLayer.Mongo;
using SupportHub.Integrations;

namespace SupportHub.IntegrationTests;

/// <summary>
/// One MongoDB (with search) per test run. Uses <c>SUPPORTHUB_TEST_MONGO</c> when set (e.g. the docker-compose
/// instance), otherwise starts <c>mongodb/mongodb-atlas-local</c> with Testcontainers. Without Docker, tests are skipped.
/// </summary>
public sealed class MongoFixture : IAsyncLifetime
{
    /// <summary>The tenant of a single-tenant test app; its settings are <c>Tenants:test:…</c>.</summary>
    public const string Tenant = "test";

    private const string Image = "mongodb/mongodb-atlas-local:preview";
    private IContainer? _container;
    private string? _connectionString;
    private string? _skipReason;

    /// <summary>The server of every test app; set once <see cref="InitializeAsync"/> ran without a skip reason.</summary>
    public string ConnectionString => _connectionString ?? "";

    public async ValueTask InitializeAsync()
    {
        var external = Environment.GetEnvironmentVariable("SUPPORTHUB_TEST_MONGO");
        if (!string.IsNullOrWhiteSpace(external))
        {
            _connectionString = external;
            return;
        }

        try
        {
            _container = new ContainerBuilder(Image)
                .WithPortBinding(27017, assignRandomHostPort: true)
                .WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy())
                .Build();
            await _container.StartAsync();
            _connectionString = $"mongodb://{_container.Hostname}:{_container.GetMappedPublicPort(27017)}/?directConnection=true";
        }
        catch (DockerUnavailableException ex)
        {
            _skipReason = $"Docker is not available ({ex.Message}). Start Docker or set SUPPORTHUB_TEST_MONGO.";
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    /// <summary>Skips the test when MongoDB is unavailable; for tests that talk to MongoDB before <see cref="CreateAppAsync"/>.</summary>
    public void SkipWhenUnavailable() => Assert.SkipWhen(_skipReason is not null, _skipReason ?? "");

    /// <summary>
    /// Builds the real service graph with a fresh database per tenant and creates their indexes. Skips the test when
    /// MongoDB is unavailable. Deliberately not <c>async</c>: the calling test runs inside the first tenant from here on
    /// (a tenant entered inside an async method would not flow back to the caller); <see cref="TestApp.Enter"/> switches.
    /// </summary>
    /// <param name="configure">Settings; tenant settings go under <c>Tenants:&lt;id&gt;:</c>.</param>
    /// <param name="configureServices">Runs after the real registrations, e.g. to stub a channel's HTTP handler.</param>
    /// <param name="tenants">Tenant ids; default <see cref="Tenant"/>.</param>
    public Task<TestApp> CreateAppAsync(
        Action<IDictionary<string, string?>>? configure = null,
        Action<IServiceCollection>? configureServices = null,
        IReadOnlyList<string>? tenants = null)
    {
        SkipWhenUnavailable();

        tenants ??= [Tenant];
        var settings = new Dictionary<string, string?> { ["Mongo:ConnectionString"] = _connectionString };
        foreach (var id in tenants)
        {
            settings[$"Tenants:{id}:Name"] = $"Shop {id}";
            settings[$"Tenants:{id}:Mongo:Database"] = $"supporthub_test_{Guid.NewGuid():N}";
        }
        configure?.Invoke(settings);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var tenantSettings = TenantSettings.Load(configuration, AppContext.BaseDirectory);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection()
            .AddLogging()
            .AddDataLayer(configuration)
            .AddCore(configuration, tenantSettings)
            .AddIntegrations(configuration, tenantSettings)
            .AddSingleton<TimeProvider>(clock)
            // Provided by the generic host in the app; workers such as the Viber webhook registrar need it.
            .AddSingleton<IHostApplicationLifetime, Microsoft.Extensions.Hosting.Internal.ApplicationLifetime>()
            .AddSingleton<IHostEnvironment>(new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { ContentRootPath = AppContext.BaseDirectory });
        configureServices?.Invoke(services);
        var app = new TestApp(services.BuildServiceProvider(), clock, tenantSettings);
        app.Enter(tenants[0]); // Left entered on purpose: it ends with the test.
        return CreateIndexesAsync(app);
    }

    private static async Task<TestApp> CreateIndexesAsync(TestApp app)
    {
        var indexes = app.Services.GetRequiredService<MongoIndexInitializer>();
        foreach (var tenant in app.Tenants.All)
        {
            using (app.Enter(tenant.Id))
            {
                await indexes.CreateAsync(TestContext.Current.CancellationToken);
            }
        }
        return app;
    }
}

public sealed class TestApp(ServiceProvider services, FakeTimeProvider clock, TenantSettings tenants) : IAsyncDisposable
{
    public IServiceProvider Services => services;
    public FakeTimeProvider Clock => clock;
    public TenantSettings Tenants => tenants;

    /// <summary>The current tenant's collections.</summary>
    public MongoContext Mongo => services.GetRequiredService<MongoContext>();

    /// <summary>Makes <paramref name="tenantId"/> current until disposed.</summary>
    public IDisposable Enter(string tenantId) => services.GetRequiredService<ITenantContext>().Enter(tenants.Find(tenantId)!);

    public async ValueTask DisposeAsync()
    {
        var client = services.GetRequiredService<IMongoClient>();
        foreach (var tenant in tenants.All)
        {
            await client.DropDatabaseAsync(tenant.Database);
        }
        await services.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class MongoCollection : ICollectionFixture<MongoFixture>
{
    public const string Name = "mongo";
}
