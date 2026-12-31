using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Attachments;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class ProviderRecoveryTests : IProviderDirectory
{
    [Theory]
    [InlineData("Retry")]
    [InlineData("Edit")]
    public async Task ValidatedBranchesAcceptQueuedMessagesWithoutAnotherProbe(string action)
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            await CheckBranchAsync(folder, action);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    private async Task CheckBranchAsync(DirectoryInfo folder, string action)
    {
        var projects = new ProjectStore(folder.CreateSubdirectory("private").FullName);

        var project = projects.Add(folder.CreateSubdirectory("work").FullName);

        var store = new PausedChatStore();

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(Reason.Cancelled) { Pause = new() };

        var state = new WorkspaceViewModel(project.Folder, new ChatLibrary(store), this) { Projects = [project] };

        var chat = ChatConversation.Create("Test", project.Folder, "example") with
        {
            Options = new ChatModelOptions { Model = "example", Connection = "local" },
            Messages = [new(ChatRole.User, "first"), new(ChatRole.Assistant, "answer")]
        };

        state.Library.Put(chat);

        state.Selected = chat.Id;

        var drafts = new DraftViewModel(state, null!, null!);

        var connections = new ConnectionViewModel(state, null!, this);

        var navigation = new NavigationViewModel(state, projects, null!, drafts, connections);

        var runs = new RunViewModel(state, drafts, _ => false, projects, runtime);

        var messages = new MessageViewModel(state, null!, drafts, navigation, runs, connections, new ChatAttachmentReader());

        await ExerciseBranchAsync(action, state, messages);
    }

    private async Task ExerciseBranchAsync(string action, WorkspaceViewModel state, MessageViewModel messages)
    {
        _discovery = new(TaskCreationOptions.RunContinuationsAsynchronously);

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        state.ConversationChanged += () =>
        {
            if (state.IsRunning)
            {
                started.TrySetResult();
            }

            if (!state.IsRunning && state.PausedQueues.Count > 0)
            {
                finished.TrySetResult();
            }
        };

        messages.MessageAction(action, action == "Retry" ? 1 : 0);

        if (action == "Edit")
        {
            await messages.SendOrStopAsync();
        }

        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        _discovery.SetResult(["example"]);

        state.Composer = "next";

        await messages.SendOrStopAsync();

        messages.Interrupt();

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("next", Assert.Single(state.Queue).Message.Text);

        Assert.Equal(0, _requests);
    }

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
