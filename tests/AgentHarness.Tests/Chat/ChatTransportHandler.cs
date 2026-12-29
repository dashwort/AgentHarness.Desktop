using System.Net;

namespace AgentHarness.Tests.Chat;

internal sealed class ChatTransportHandler(string? responseBody = null) : HttpMessageHandler
{
    public string Body { get; private set; } = "";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(responseBody ?? """{"choices":[{"message":{"content":"ok"}}]}""")
        };

        return response;
    }
}
