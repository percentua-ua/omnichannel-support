using System.Net;
using System.Text;

namespace SupportHub.ApiTests;

public sealed class TenantRoutingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [Trait("Req", "TEN-021")]
    [InlineData("GET", "/api/t/shoes/conversations")]
    [InlineData("GET", "/api/t/Perfume/conversations")]
    [InlineData("POST", "/webhooks/shoes/telegram")]
    [InlineData("POST", "/hubs/t/shoes/inbox/negotiate?negotiateVersion=1")]
    public async Task An_unknown_tenant_is_a_404_problem(string method, string path)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (method == "POST")
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    [Trait("Req", "TEN-020")]
    [Trait("Req", "TEN-022")]
    public async Task Api_routes_without_a_tenant_are_404_whatever_header_or_query_names_one()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/conversations?tenant=perfume", UriKind.Relative));
        request.Headers.Add("X-Tenant", "perfume");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    [Trait("Req", "TEN-028")]
    public async Task The_icon_of_an_unconfigured_tenant_is_404()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/api/tenants/shoes/icon", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
