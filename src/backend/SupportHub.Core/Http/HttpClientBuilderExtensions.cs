using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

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
}
