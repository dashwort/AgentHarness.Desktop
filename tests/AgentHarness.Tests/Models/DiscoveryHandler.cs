using System.Net;

namespace AgentHarness.Tests.Models;

internal sealed class DiscoveryHandler(string body) : HttpMessageHandler
{
    internal HttpRequestMessage? Request
    {
        get; private set;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Request = request;

        var result = Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });

        return result;
    }
}
