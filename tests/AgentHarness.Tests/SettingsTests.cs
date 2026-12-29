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

    [Theory]
    [InlineData("ollama", "https://example.org", 0)]
    [InlineData("compatible", "http://localhost:8080", 0)]
    [InlineData("ollama", "http://localhost:11434", 1)]
    public async Task OnlyLocalOllamaSupportsConfirmedDownloads(string provider, string endpoint, int expected)
    {
        var settings = new TestConnectionSettings();

        var model = new SettingsViewModel(new(), settings, false);

        model.Select(new(Provider: provider, Endpoint: endpoint));

        await model.DownloadAsync("tag");

        Assert.Equal(0, settings.Downloads);

        await model.DownloadAsync("tag");

        Assert.Equal(expected, settings.Downloads);
    }

    [Fact]
    public async Task LateDownloadErrorCannotReplaceNewConnectionStatus()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var model = new SettingsViewModel(new(), new TestConnectionSettings { Pending = pending }, false);

        string status = "";

        model.StatusChanged += message => status = message;

        model.Select(new());

        await model.DownloadAsync("tag");

        var transfer = model.DownloadAsync("tag");

        model.Select(new("Other"));

        await model.RefreshAsync();

        pending.SetException(new IOException("old download"));

        await transfer;

        Assert.Contains("Connected", status);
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
