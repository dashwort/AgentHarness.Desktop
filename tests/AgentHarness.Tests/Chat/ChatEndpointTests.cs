using AgentHarness.Chat.Models;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatEndpointTests
{
    [Theory]
    [InlineData("http://example.com/v1")]
    [InlineData("https://user:password@example.com/v1")]
    [InlineData("https://example.com/v1?key=secret")]
    public void RejectsUnsafeEndpoints(string endpoint)
    {
        var options = new ChatModelOptions("openai", "model", endpoint);

        Assert.Throws<ArgumentException>(() => options.Validate());
    }

    [Theory]
    [InlineData("https://api.openai.com/v1", true)]
    [InlineData("https://example.com/v1", false)]
    [InlineData("http://localhost:11434", false)]
    public void OnlySendsTheDefaultKeyToOpenAi(string endpoint, bool allowed)
    {
        var options = new ChatModelOptions("openai", "model", endpoint);

        Assert.Equal(allowed, options.CanUseOpenAiKey);
    }
}
