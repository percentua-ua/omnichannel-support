using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SupportHub.Api.Controllers;
using SupportHub.Auth;
using SupportHub.Common.Dtos;
using SupportHub.Common.Enums;
using SupportHub.Core.Tenancy;

namespace SupportHub.ApiTests;

/// <summary>
/// Who may call what. "Allowed" means authorization passed: the answer is neither 401 nor 403 (the endpoint may then fail
/// on the missing database, which is fine here).
/// </summary>
public sealed class AuthorizationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Id = "0123456789abcdef01234567";

    public static TheoryData<string, string, string?> OperatorEndpoints => new()
    {
        { "GET", "conversations", null },
        { "GET", $"conversations/{Id}", null },
        { "GET", $"conversations/{Id}/messages", null },
        { "GET", $"conversations/{Id}/draft", null },
        { "POST", $"conversations/{Id}/messages", """{"text":"Hello"}""" },
        { "POST", $"conversations/{Id}/messages/template", """{"name":"t","language":"en","parameters":[]}""" },
        { "GET", "channels/whatsapp/templates", null },
        { "POST", $"conversations/{Id}/read", null },
        { "POST", $"conversations/{Id}/status", """{"status":"Closed"}""" },
        { "POST", $"conversations/{Id}/drafts/regenerate", null },
        { "GET", $"messages/{Id}/attachments/0/image", null },
        { "POST", $"drafts/{Id}/approve", """{"finalText":null}""" },
        { "POST", $"drafts/{Id}/reject", """{"reason":null}""" },
        { "GET", "knowledge/status", null },
        { "GET", "knowledge/search?q=shipping", null },
        { "GET", "knowledge/documents", null },
        { "GET", $"knowledge/documents/{Id}/content", null },
        { "GET", "jobs", null },
        { "GET", "system/status", null },
        { "HUB", "negotiate", null }
    };

    public static TheoryData<string, string, string?> AdminEndpoints => new()
    {
        { "POST", "knowledge/sync", """{"full":false}""" },
        { "UPLOAD", "knowledge/documents", null },
        { "DELETE", $"knowledge/documents/{Id}", null },
        { "DELETE", $"conversations/{Id}", null },
        { "POST", $"jobs/{Id}/retry", null },
        { "POST", "simulator/messages", """{"customerName":"Test","text":"Hi"}""" }
    };

    [Theory]
    [Trait("Req", "AUTH-012")]
    [Trait("Req", "AUTH-022")]
    [MemberData(nameof(OperatorEndpoints))]
    public async Task An_operator_may_use_the_operator_endpoints_of_their_tenant_only(string method, string path, string? body)
    {
        using var client = await factory.ClientAsAsync(ApiFactory.PerfumeOperator);

        Assert.True(IsAllowed(await SendAsync(client, method, "perfume", path, body)), "perfume");
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(client, method, "bags", path, body));
    }

    [Theory]
    [Trait("Req", "AUTH-012")]
    [Trait("Req", "AUTH-022")]
    [Trait("Req", "INB-030")]
    [MemberData(nameof(AdminEndpoints))]
    public async Task Admin_endpoints_need_a_tenant_admin_of_that_tenant(string method, string path, string? body)
    {
        using var operatorClient = await factory.ClientAsAsync(ApiFactory.PerfumeOperator);
        using var bagsAdmin = await factory.ClientAsAsync(ApiFactory.BagsAdmin);

        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(operatorClient, method, "perfume", path, body));
        Assert.True(IsAllowed(await SendAsync(bagsAdmin, method, "bags", path, body)), "bags admin on bags");
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(bagsAdmin, method, "perfume", path, body));
    }

    [Theory]
    [Trait("Req", "AUTH-012")]
    [MemberData(nameof(OperatorEndpoints))]
    [MemberData(nameof(AdminEndpoints))]
    public async Task A_super_admin_may_use_every_endpoint_of_every_tenant(string method, string path, string? body)
    {
        using var client = await factory.ClientAsAsync(ApiFactory.SuperAdmin);

        Assert.True(IsAllowed(await SendAsync(client, method, "perfume", path, body)), "perfume");
        Assert.True(IsAllowed(await SendAsync(client, method, "bags", path, body)), "bags");
    }

    [Theory]
    [Trait("Req", "AUTH-020")]
    [Trait("Req", "AUTH-021")]
    [MemberData(nameof(OperatorEndpoints))]
    [MemberData(nameof(AdminEndpoints))]
    public async Task Without_a_token_every_tenant_endpoint_is_401(string method, string path, string? body)
    {
        using var client = await factory.ClientAsAsync(null);

        Assert.Equal(HttpStatusCode.Unauthorized, await SendAsync(client, method, "perfume", path, body));
    }

    [Theory]
    [Trait("Req", "AUTH-020")]
    [Trait("Req", "AUTH-021")]
    [InlineData("/api/tenants")]
    [InlineData("/api/me")]
    [InlineData("/api/t/perfume/conversations")]
    [InlineData("/api/auth/sessions")]
    public async Task Unauthenticated_api_calls_are_401_problems_without_a_redirect(string path)
    {
        using var client = await factory.ClientAsAsync(null);

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Headers.Location);
        Assert.Equal("Bearer", response.Headers.WwwAuthenticate.Single().Scheme);
    }

    [Fact]
    [Trait("Req", "AUTH-021")]
    public async Task Forbidden_calls_are_403_problems()
    {
        using var client = await factory.ClientAsAsync(ApiFactory.PerfumeOperator);

        using var response = await client.GetAsync(new Uri("/api/t/bags/jobs", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [Trait("Req", "AUTH-020")]
    [InlineData("GET", "/health")]
    [InlineData("GET", "/health/ready")]
    [InlineData("GET", "/")]
    [InlineData("GET", "/no-access")]
    [InlineData("GET", "/login")]
    [InlineData("GET", "/webhooks/meta/instagram")]
    [InlineData("POST", "/webhooks/bags/telegram")]
    [InlineData("POST", "/webhooks/perfume/viber")]
    public async Task Health_webhooks_and_the_ui_shell_need_no_token(string method, string path)
    {
        using var client = await factory.ClientAsAsync(null);
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (method == "POST")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.True(IsAllowed(response.StatusCode), $"{path}: {response.StatusCode}");
    }

    [Fact]
    [Trait("Req", "AUTH-008")]
    public async Task Expired_and_unknown_access_tokens_are_401()
    {
        var tokens = await factory.SignInAsync(ApiFactory.PerfumeOperator);
        using var client = await factory.ClientAsAsync(null);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/api/me"));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(client, "/api/me"));

        await using var expiring = new ApiFactory();
        var shortLived = await expiring.SignInAsync(ApiFactory.PerfumeOperator);
        using var expiringClient = await expiring.ClientAsAsync(null);
        expiringClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", shortLived.AccessToken);
        expiring.Clock.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(expiringClient, "/api/me"));
    }

    [Fact]
    [Trait("Req", "AUTH-008")]
    public async Task A_token_of_a_user_removed_from_the_configuration_is_401()
    {
        // StartAsync does not check the configuration (Google sign-in does), so this is a session of a removed user.
        var tokens = await factory.SignInAsync("removed@example.test");
        using var client = await factory.ClientAsAsync(null);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/api/me"));
        Assert.DoesNotContain(factory.Sessions.Tokens, t => t.Hash == SessionService.Hash(tokens.AccessToken));
    }

    [Fact]
    [Trait("Req", "AUTH-023")]
    public async Task Tenant_list_and_icons_show_only_accessible_tenants()
    {
        using var operatorClient = await factory.ClientAsAsync(ApiFactory.PerfumeOperator);
        using var admin = await factory.ClientAsAsync(ApiFactory.SuperAdmin);
        var tenants = factory.Services.GetRequiredService<TenantSettings>().All;
        var users = factory.Services.GetRequiredService<AuthSettings>();

        // The list endpoint reads the catalog from MongoDB (not reachable here), so its filter is checked directly.
        Assert.Equal(["perfume"], TenantsController.Accessible(tenants, users.Find(ApiFactory.PerfumeOperator)).Select(t => t.Id));
        Assert.Equal(["bags", "perfume"], TenantsController.Accessible(tenants, users.Find(ApiFactory.SuperAdmin)).Select(t => t.Id).Order());
        Assert.Empty(TenantsController.Accessible(tenants, null));
        Assert.True(IsAllowed(await GetStatusAsync(operatorClient, "/api/tenants")));
        // An icon is served from the configured SVG when the catalog has none, so the database is not needed.
        Assert.Equal(HttpStatusCode.NotFound, await GetStatusAsync(operatorClient, "/api/tenants/bags/icon"));
        Assert.NotEqual(HttpStatusCode.NotFound, await GetStatusAsync(admin, "/api/tenants/bags/icon"));
    }

    [Fact]
    [Trait("Req", "AUTH-024")]
    public async Task Me_returns_the_effective_roles()
    {
        using var manager = await factory.ClientAsAsync(ApiFactory.BagsAdmin);
        using var admin = await factory.ClientAsAsync(ApiFactory.SuperAdmin);
        var ct = TestContext.Current.CancellationToken;

        var me = await manager.GetFromJsonAsync<MeDto>("/api/me", Json, ct);
        var superAdmin = await admin.GetFromJsonAsync<MeDto>("/api/me", Json, ct);

        Assert.Equal(ApiFactory.BagsAdmin, me!.Email);
        Assert.Equal("Test user", me.Name);
        Assert.False(me.IsSuperAdmin);
        Assert.Equal([new TenantAccessDto("bags", TenantRole.TenantAdmin), new TenantAccessDto("perfume", TenantRole.Operator)], me.Tenants);
        Assert.True(superAdmin!.IsSuperAdmin);
        Assert.Equal([new TenantAccessDto("bags", TenantRole.TenantAdmin), new TenantAccessDto("perfume", TenantRole.TenantAdmin)], superAdmin.Tenants);
    }

    [Fact]
    [Trait("Req", "AUTH-026")]
    public async Task The_service_token_may_only_list_tenants_and_queue_a_knowledge_sync()
    {
        await using var withToken = new ApiFactory { Settings = new Dictionary<string, string?> { ["Auth:ServiceToken"] = "service-token-for-tests" } };
        using var client = await withToken.ClientAsAsync(null);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "service-token-for-tests");

        Assert.True(IsAllowed(await GetStatusAsync(client, "/api/tenants")));
        Assert.True(IsAllowed(await SendAsync(client, "POST", "bags", "knowledge/sync", """{"full":false}""")));
        Assert.True(IsAllowed(await SendAsync(client, "POST", "perfume", "knowledge/sync", """{"full":false}""")));

        var refused = OperatorEndpoints.Concat(AdminEndpoints)
            .Select(row => row.Data)
            .Where(endpoint => endpoint.Item2 != "knowledge/sync");
        foreach (var (method, path, body) in refused)
        {
            Assert.True(HttpStatusCode.Forbidden == await SendAsync(client, method, "bags", path, body), $"{method} {path}");
        }
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/api/auth/sessions"));
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/api/me"));
        Assert.Equal(HttpStatusCode.Forbidden, await GetStatusAsync(client, "/api/tenants/bags/icon"));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "wrong-token");
        Assert.Equal(HttpStatusCode.Unauthorized, await GetStatusAsync(client, "/api/tenants"));
    }

    [Fact]
    [Trait("Req", "AUTH-011")]
    public async Task Invalid_auth_configuration_stops_startup()
    {
        await using var invalid = new ApiFactory
        {
            Settings = new Dictionary<string, string?>
            {
                ["Auth:Users:200:Email"] = "new@example.test",
                ["Auth:Users:200:Tenants:shoes"] = "Operator",
            }
        };

        var error = Assert.ThrowsAny<Exception>(() => invalid.CreateClient());

        var message = error is InvalidOperationException ? error.Message : error.InnerException?.Message ?? error.Message;
        Assert.Contains("unknown tenant 'shoes'", message, StringComparison.Ordinal);
    }

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    private static bool IsAllowed(HttpStatusCode status) => status is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

    private static async Task<HttpStatusCode> GetStatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, string method, string tenant, string path, string? body)
    {
        var url = method == "HUB" ? $"/hubs/t/{tenant}/inbox/negotiate?negotiateVersion=1" : $"/api/t/{tenant}/{path}";
        using var request = new HttpRequestMessage(method is "HUB" or "UPLOAD" ? HttpMethod.Post : new HttpMethod(method), new Uri(url, UriKind.Relative));
        if (method == "UPLOAD")
        {
            var form = new MultipartFormDataContent();
            form.Add(new ByteArrayContent("# Title"u8.ToArray()), "files", "notes.md");
            request.Content = form;
        }
        else if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }
}
