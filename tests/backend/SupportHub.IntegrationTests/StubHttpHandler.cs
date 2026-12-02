using System.Net;
using System.Text;

namespace SupportHub.IntegrationTests;

/// <summary>Answers every request with <paramref name="respond"/> and records the request URIs.</summary>
internal sealed class StubHttpHandler(Func<HttpRequestMessage, (HttpStatusCode Status, string Json)> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        var (status, json) = respond(request);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}
