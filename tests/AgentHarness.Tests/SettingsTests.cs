using AgentHarness.Workspace.Models;
using AgentHarness.Chat.Models;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests;

public sealed class SettingsTests
{
    [Fact]
    public async Task ChangingEndpointInvalidatesTestedModels()
    {
        var model = new SettingsViewModel(new(), new TestConnectionSettings(), false);

        model.Select(new());

        await model.RefreshAsync();

        model.Update(new(Endpoint: "https://other.example", Model: "local"), "", false, 0);

        Assert.Throws<ArgumentException>(model.Commit);
    }

    [Fact]
    public void SwitchingBackRestoresCurrentChatLimits()
    {
        var options = new ChatModelOptions(Window: 8000, Think: true) { Connection = "A", CommandMinutes = 7 };

        var model = new SettingsViewModel(options, new TestConnectionSettings(), false);

        model.Select(new("B")
        {
            Window = 16000
        });

        Assert.Equal(16000, model.Profile.Window);

        model.Select(new("A")
        {
            Window = 32000
        });

        Assert.Equal(8000, model.Profile.Window);

        Assert.Equal(7, model.Profile.CommandMinutes);

        Assert.True(model.Profile.Think);
    }

    [Fact]
    public void ChangingAddressCannotForwardSavedKey()
    {
        var original = new ConnectionProfile { Credential = "stored", Endpoint = "https://old" };

        var edited = original.AtAddress("https://new", "", false);

        Assert.Null(edited.Credential);

        Assert.Equal("https://new", edited.Endpoint);
    }

    [Fact]
    public void ChangingAddressRequiresClearingOldEnvironmentBinding()
    {
        var original = new ConnectionProfile { EnvironmentKey = "API_KEY", Endpoint = "https://old" };

        Assert.Throws<ArgumentException>(() => original.AtAddress("https://new", "API_KEY", false));
    }

    [Fact]
    public void MissingPreferenceNeverSilentlySelectsAnotherModel()
    {
        var original = new ConnectionProfile { Model = "missing" };

        Assert.Null(original.SelectModel(["different"]));
    }
}
