using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using SupportHub.Common.Tenancy;

namespace SupportHub.Core.Http;

public static class HttpClientBuilderExtensions
{
    /// <summary>
    /// Typed clients here are captured by singletons, so the factory never rotates their handler;
    /// recycling pooled connections instead keeps DNS changes visible.
    /// </summary>
    public static IHttpClientBuilder ForSingletonConsumers(this IHttpClientBuilder builder) =>
        builder
            .UseSocketsHttpHandler((handler, _) => handler.PooledConnectionLifetime = TimeSpan.FromMinutes(5))
            .SetHandlerLifetime(Timeout.InfiniteTimeSpan);

    /// <summary>LLM and embedding calls can take tens of seconds; the defaults (10s per attempt) are too tight.</summary>
    public static IHttpStandardResiliencePipelineBuilder AddSlowApiResilienceHandler(this IHttpClientBuilder builder) =>
        builder.AddStandardResilienceHandler(options =>
        {
            options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(90);
            options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(180);
            options.TotalRequestTimeout.Timeout = TimeSpan.FromMinutes(4);
        });

    /// <summary>
    /// One pipeline (retry and circuit-breaker state) per tenant, for clients that call with the tenant's own key or
    /// account: one tenant's bad key or exhausted quota doesn't open the circuit for the others.
    /// The selector also runs once when the handler is built (often at startup, outside any tenant), so it must not
    /// throw there; real requests always run inside a tenant.
    /// </summary>
    public static IHttpStandardResiliencePipelineBuilder PerTenant(this IHttpStandardResiliencePipelineBuilder builder) =>
        builder.SelectPipelineBy(services =>
        {
            var tenantContext = services.GetRequiredService<ITenantContext>();
            return _ => tenantContext.TryGetCurrent(out var tenant) ? tenant.Id : "(no tenant)";
        });
}
