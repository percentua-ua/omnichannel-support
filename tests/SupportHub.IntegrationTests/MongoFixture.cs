using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using SupportHub.Core;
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
    private const string Image = "mongodb/mongodb-atlas-local:preview";
    private IContainer? _container;
    private string? _connectionString;
    private string? _skipReason;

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

    /// <summary>Builds the real service graph against a fresh database. Skips the test when MongoDB is unavailable.</summary>
    /// <param name="configureServices">Runs after the real registrations, e.g. to stub a channel's HTTP handler.</param>
    public async Task<TestApp> CreateAppAsync(
        Action<IDictionary<string, string?>>? configure = null, Action<IServiceCollection>? configureServices = null)
    {
        Assert.SkipWhen(_skipReason is not null, _skipReason ?? "");

        var database = $"supporthub_test_{Guid.NewGuid():N}";
        var settings = new Dictionary<string, string?>
        {
            ["Mongo:ConnectionString"] = _connectionString,
            ["Mongo:Database"] = database
        };
        configure?.Invoke(settings);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero));
        var services = new ServiceCollection()
            .AddLogging()
            .AddDataLayer(configuration)
            .AddCore(configuration)
            .AddIntegrations(configuration)
            .AddSingleton<TimeProvider>(clock)
            // Provided by the generic host in the app; hosted services such as the Viber webhook registrar need it.
            .AddSingleton<IHostApplicationLifetime, Microsoft.Extensions.Hosting.Internal.ApplicationLifetime>();
        configureServices?.Invoke(services);
        var provider = services.BuildServiceProvider();

        var initializer = provider.GetServices<IHostedService>().OfType<MongoIndexInitializer>().Single();
        await initializer.StartAsync(TestContext.Current.CancellationToken);

        return new TestApp(provider, clock, database);
    }
}

public sealed class TestApp(ServiceProvider services, FakeTimeProvider clock, string database) : IAsyncDisposable
{
    public IServiceProvider Services => services;
    public FakeTimeProvider Clock => clock;
    public MongoContext Mongo => services.GetRequiredService<MongoContext>();

    public async ValueTask DisposeAsync()
    {
        await services.GetRequiredService<IMongoClient>().DropDatabaseAsync(database);
        await services.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class MongoCollection : ICollectionFixture<MongoFixture>
{
    public const string Name = "mongo";
}
