namespace SupportHub.Auth;

/// <summary>
/// Marks the only endpoints the service-token principal may call (AUTH-026). Without it the service token is refused
/// (403) whatever the endpoint's policies; with it, it still has to pass them as TenantAdmin of every tenant.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class AllowServiceTokenAttribute : Attribute;
