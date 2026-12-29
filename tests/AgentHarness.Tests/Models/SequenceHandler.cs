using System.Net;

namespace AgentHarness.Tests.Models;

internal sealed class SequenceHandler(params string[] responses) : HttpMessageHandler
{
    internal List<string> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Requests.Add(await request.Content!.ReadAsStringAsync(token));

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responses[Requests.Count - 1])
        };

        return response;
    }
}
