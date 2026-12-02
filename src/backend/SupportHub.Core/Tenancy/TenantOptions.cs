using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SupportHub.Common.Tenancy;

namespace SupportHub.Core.Tenancy;

public static class TenantOptions
{
    /// <summary>
    /// Binds <typeparamref name="T"/> from <c>Tenants:&lt;id&gt;:&lt;sectionName&gt;</c> as named options, one per tenant,
    /// validated at startup, and makes <see cref="IOptions{T}"/> return the current tenant's value. Consumers read
    /// <c>.Value</c> per call and never cache it.
    /// </summary>
    /// <param name="isValid">Optional rule, e.g. "every key is set once the channel is configured".</param>
    /// <param name="rule">Describes <paramref name="isValid"/> in the startup error.</param>
    public static IServiceCollection AddTenantOptions<T>(
        this IServiceCollection services,
        IConfiguration configuration,
        TenantSettings tenants,
        string sectionName,
        Func<T, bool>? isValid = null,
        string rule = "")
        where T : class
    {
        foreach (var tenant in tenants.All)
        {
            var key = $"{TenantSettings.SectionName}:{tenant.Id}:{sectionName}";
            var options = services.AddOptions<T>(tenant.Id).Bind(configuration.GetSection(key));
            if (isValid is not null)
            {
                options.Validate(isValid, $"{key}: {rule}").ValidateOnStart();
            }
        }
        return services.AddSingleton<IOptions<T>, TenantOptions<T>>();
    }
}

internal sealed class TenantOptions<T>(IOptionsMonitor<T> monitor, ITenantContext tenantContext) : IOptions<T> where T : class
{
    public T Value => monitor.Get(tenantContext.Current.Id);
}
