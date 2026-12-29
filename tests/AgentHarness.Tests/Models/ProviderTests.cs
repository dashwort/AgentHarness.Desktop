using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Chat.Models;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Models;

public class ProviderTests
{
    [Fact]
    public void DesktopDefaultsToOllama()
    {
        Assert.Equal("ollama", new ChatModelOptions().Provider);
    }

    [Fact]
    public void ChatSwitchRequiresConsentForMovedEndpointAndCredentialReplacement()
    {
        var chat = new ChatModelOptions(Model: "local");

        var moved = chat with
        {
            Endpoint = "https://example.org"
        };

        Assert.True(chat.RequiresConfirmation(moved, false));

        Assert.True(chat.RequiresConfirmation(chat, true));

        Assert.False(chat.RequiresConfirmation(chat, false));
    }
}
