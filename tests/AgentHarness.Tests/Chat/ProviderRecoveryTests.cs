using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class ProviderRecoveryTests : IProviderDirectory
{
    private bool _online;

    private TaskCompletionSource<string[]>? _discovery;
    private int _requests;

    [Fact]
    public async Task SendSharesThePendingDiscovery()
    {
        _discovery = new(TaskCreationOptions.RunContinuationsAsynchronously);

        var (state, connections, _) = CreateWorkspace();

        var chat = state.SelectedChat!;

        var checking = connections.CheckSelectionAsync();

        var sending = connections.ReadyChatAsync(chat.Id);

        _discovery.SetResult(["example"]);

        await checking;

        Assert.Same(chat, await sending);

        Assert.Equal(1, _requests);
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(403, false)]
    [InlineData(408, true)]
    [InlineData(429, true)]
    [InlineData(503, true)]
    public void RetryOnlyTransientFailures(int code, bool retry)
    {
        var error = new HttpRequestException("error", null, (System.Net.HttpStatusCode)code);

        Assert.Equal(retry, ConnectionIssues.ActionFor(error) == ProviderAction.Retry);
    }

    private string[]? _initial;

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "other")]
    public async Task RechecksAfterOutageWithoutOpeningSettings(bool automatic, string? available)
    {
        _initial = available?.Split(',', StringSplitOptions.RemoveEmptyEntries);

        var (state, connections, dialogs) = CreateWorkspace();

        var chat = state.SelectedChat!;

        state.Composer = "draft";

        string? notice = null;

        state.ConnectionChanged += (message, _) => notice = message;

        await connections.CheckSelectionAsync();

        Assert.Null(await connections.ReadyChatAsync(chat.Id));

        Assert.False(dialogs.SettingsRequested);

        Assert.Equal("draft", state.Composer);

        _online = true;

        if (automatic)
        {
            await connections.RetryIfOfflineAsync();

            Assert.Null(notice);
        }

        Assert.Same(chat, await connections.ReadyChatAsync(chat.Id));

        Assert.False(dialogs.SettingsRequested);
    }

    private (WorkspaceViewModel, ConnectionViewModel, PausedDialogs) CreateWorkspace()
    {
        var chat = ChatConversation.Create("Test", "folder", "example") with
        {
            Options = new ChatModelOptions { Model = "example", Connection = "local" }
        };

        var state = new WorkspaceViewModel("folder", new ChatLibrary(null!), this) { Selected = chat.Id };

        state.Library.Put(chat);

        var dialogs = new PausedDialogs();

        var result = (state, new ConnectionViewModel(state, dialogs, this), dialogs);

        return result;
    }

    [Fact]
    public async Task ManualResumeLeavesQueuePausedWhileOffline()
    {
        var (state, connections, dialogs) = CreateWorkspace();

        var chat = state.SelectedChat!;

        state.Queue.Add(new(chat.Id, new(ChatRole.User, "queued"), new(chat.Workspace)));

        state.PausedQueues.Add(chat.Id);

        var messages = new MessageViewModel(state, dialogs, null!, null!, null!, connections, null!);

        await connections.CheckSelectionAsync();

        await messages.ResumeQueueAsync(chat.Id);

        Assert.Single(state.Queue);

        Assert.Contains(chat.Id, state.PausedQueues);

        Assert.Equal(2, _requests);
    }

    bool IProviderDirectory.Supports(string provider) => true;

    string IProviderDirectory.Describe(Exception error, string provider) => "Offline";

    void IProviderDirectory.Load() => throw new NotSupportedException();

    ChatModelOptions IProviderDirectory.Defaults()
    {
        throw new NotSupportedException();
    }

    ProviderChoice IProviderDirectory.Match(ChatModelOptions options)
    {
        var choice = new ProviderChoice("local", options.Provider, options.Model, options.Endpoint, true);

        return choice;
    }

    Task<string[]> IProviderDirectory.DiscoverAsync(ProviderChoice choice, CancellationToken token)
    {
        _requests++;

        if (_discovery != null)
        {
            return _discovery.Task;
        }

        if (!_online && _initial != null)
        {
            var initial = Task.FromResult(_initial);

            return initial;
        }

        if (!_online)
        {
            throw new HttpRequestException();
        }

        var result = Task.FromResult(new[] { "example" });

        return result;
    }

    string? IProviderDirectory.SelectModel(ProviderChoice choice, string wanted, string[] models)
    {
        string? model = models.SingleOrDefault(name => name == wanted);

        return model;
    }

    void IProviderDirectory.SaveSelection(ProviderChoice choice, string model) => throw new NotSupportedException();
}
