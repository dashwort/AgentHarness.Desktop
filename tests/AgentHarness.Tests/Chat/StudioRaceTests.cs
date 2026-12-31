using AgentHarness.Adapters.Models.Providers;
using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Attachments;
using AgentHarness.Chat.ConversationState;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class StudioRaceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    [Fact]
    public async Task ClosingBeforeRestorePreservesThePreviousDraft()
    {
        var store = new ChatUiStateStore(_root.FullName);

        var chat = ChatConversation.Create("Test", _root.FullName, "example");

        store.Save(new(chat.Id, [new(chat.Id, "previous", [], null, null, null, [])]));

        var state = new WorkspaceViewModel(_root.FullName, new ChatLibrary(null!), null!);

        state.Library.Put(chat);

        var drafts = new DraftViewModel(state, new DesktopUiState(store), null!);

        drafts.StopAll();

        Assert.Equal("previous", Assert.Single(store.Load()!.Drafts).Text);

        await drafts.RestoreUiStateAsync();

        state.Selected = chat.Id;

        state.Composer = "replacement";

        drafts.StopAll();

        Assert.Equal("replacement", Assert.Single(store.Load()!.Drafts).Text);
    }

    [Fact]
    public void NewTextSurvivesFailedRun()
    {
        var state = new WorkspaceViewModel(_root.FullName, new ChatLibrary(null!), null!);

        var drafts = new DraftViewModel(state, null!, null!);

        var chat = ChatConversation.Create("Test", _root.FullName, "example") with
        {
            Messages = [new(ChatRole.User, "first"), new(ChatRole.Assistant, "")]
        };

        state.Selected = chat.Id;

        state.Composer = "next";

        drafts.RecoverFailure(chat, "Failed");

        Assert.Equal("next", state.Composer);

        Assert.Null(drafts.Draft(chat.Id).Editing);
    }

    [Fact]
    public async Task ReviewIsBlockedAcrossChatsUntilIdle()
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore();

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(Reason.Completed) { Pause = new() };

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        var permissions = new ProjectViewModel(state, projects, null!, runtime);

        string? notice = null;

        state.StatusChanged += text => notice = text;

        await messages.SendOrStopAsync();

        var original = state.Selected;

        var other = ChatConversation.Create("Other", project.Folder, "example");

        state.Library.Put(other);

        state.Selected = other.Id;

        permissions.SetReviewFiles(true);

        Assert.False(Assert.Single(projects.Load()).ReviewFiles);

        Assert.Contains("running", notice);

        state.Selected = original;

        await FinishQueueAsync(state, messages, runtime, true);

        permissions.SetReviewFiles(true);

        Assert.True(Assert.Single(projects.Load()).ReviewFiles);
    }

    [Fact]
    public void StaleReviewChangeCannotReplaceLowerAccess()
    {
        var store = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = store.Add(_root.CreateSubdirectory("project").FullName);

        var state = new WorkspaceViewModel(project.Folder, new ChatLibrary(null!), null!)
        {
            Selected = "selected",
            Projects = [project]
        };

        var window = new ProjectViewModel(state, store, null!, null!);

        store.Update(project, project with
        {
            Access = Profile.ReadOnly
        });

        Assert.Throws<InvalidOperationException>(() => window.SetReviewFiles(true));

        Assert.Equal(Profile.ReadOnly, Assert.Single(store.Load()).Access);

        Assert.Equal(Profile.ReadOnly, state.CurrentProject!.Access);
    }

    [Theory]
    [InlineData(Reason.TimeLimit)]
    [InlineData(Reason.Cancelled)]
    public async Task PendingToolRequiresReviewAfterReload(Reason reason)
    {
        var runtime = new RecordedChatRuntime(reason);

        using var execution = new AgentHarness.Workspace.Controllers.ChatExecution(runtime, _ => false, () => { }, null!);

        var chat = ChatConversation.Create("test", _root.FullName, "test");

        var user = new ChatMessage(ChatRole.User, "request");

        var status = await execution.StartAsync(chat, user, Guid.NewGuid().ToString("N"), false);

        var store = new ChatStore(_root.FullName);

        await store.SaveAsync(chat with
        {
            Messages = [user, execution.Snapshot(status)]
        });

        var loaded = await store.LoadAsync(chat.Id);

        Assert.True(loaded.Messages[^1].RequiresWorkspaceReview);

        var reply = loaded.Messages[^1];

        Assert.Contains("revision 7", ChatProgress.Inspection(reply));

        Assert.Contains("write-7", ChatProgress.Inspection(reply));

        Assert.Contains(reply.SessionId!, ChatProgress.Inspection(reply));

        Assert.False(ChatProgress.CanResume(reply));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Reason.ModelError)]
    [InlineData(Reason.Completed)]
    public async Task FailureAfterToolDoesNotRestoreDraftAndRequiresReview(Reason? reason)
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore();

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(reason)
        {
            DispatchTool = true
        };

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        await SendAndFinishAsync(state, messages);

        Assert.Empty(state.Composer);

        Assert.True(store.Saved!.Messages[^1].RequiresWorkspaceReview);
    }

    [Fact]
    public void MissingCheckRequiresConfirmationToResumeEvenWhenNoChangeWasObserved()
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var runtime = new RecordedChatRuntime(Reason.Completed);

        var dialogs = new PausedDialogs();

        dialogs.Decision.SetResult(false);

        var (state, messages) = CreateWorkspace(projects, project, new PausedChatStore(), runtime, dialogs);

        var previous = new ChatMessage(ChatRole.Assistant, "Check outstanding")
        {
            SessionId = "saved-session",
            SessionRevision = 7,
            CanResume = true,
            Status = "Partial"
        };

        state.Library.Put(state.SelectedChat! with
        {
            Messages = [new(ChatRole.User, "/check exit 0"), previous]
        });

        messages.MessageAction("Resume", 1);

        Assert.Contains("saved-session", dialogs.Notice);

        Assert.Contains("revision 7", dialogs.Notice);

        Assert.False(runtime.Started);

        Assert.Equal(previous, state.SelectedChat!.Messages[^1]);
    }

    [Fact]
    public void PendingOperationCannotResumeAndRetryRequiresExplicitReview()
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var runtime = new RecordedChatRuntime(Reason.ModelError);

        var dialogs = new PausedDialogs();

        dialogs.Decision.SetResult(false);

        var (state, messages) = CreateWorkspace(projects, project, new PausedChatStore(), runtime, dialogs);

        var previous = new ChatMessage(ChatRole.Assistant, "Cancelled")
        {
            SessionId = "saved-session",
            SessionRevision = 7,
            PendingOperationId = "pending-write",
            RequiresWorkspaceReview = true,
            Status = "Cancelled"
        };

        state.Library.Put(state.SelectedChat! with
        {
            Messages = [new(ChatRole.User, "test"), previous]
        });

        messages.MessageAction("Resume", 1);

        Assert.Null(dialogs.Notice);

        messages.MessageAction("Retry", 1);

        Assert.Contains("pending-write", dialogs.Notice);

        Assert.Contains("revision 7", dialogs.Notice);

        Assert.Single(state.Library.All);

        Assert.False(runtime.Started);

        Assert.Equal("first", state.Composer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FullAccessConfirmationCannotSurviveProjectSwitchOrRunStart(bool switching)
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var dialogs = new PausedDialogs();

        var runtime = new RecordedChatRuntime(Reason.Cancelled);

        var (state, _) = CreateWorkspace(projects, project, new PausedChatStore(), runtime);

        var model = new ProjectViewModel(state, projects, dialogs, runtime);

        var confirm = model.SetAccessAsync(Profile.FullAccess);

        using var execution = new AgentHarness.Workspace.Controllers.ChatExecution(runtime, _ => false, () => { }, state.Providers);

        if (switching)
        {
            state.Workspace = _root.CreateSubdirectory("other").FullName;
        }
        else
        {
            state.Runs.Add(state.Selected!, execution);
        }

        dialogs.Decision.SetResult(true);

        await confirm;

        Assert.Equal(Profile.Project, Assert.Single(projects.Load()).Access);
    }

    [Fact]
    public void AStaleWindowCannotReplaceAnotherWindowsDrafts()
    {
        var first = new ChatUiStateStore(_root.FullName);

        var second = new ChatUiStateStore(_root.FullName);

        Assert.Null(first.Load());

        Assert.Null(second.Load());

        var id = Guid.NewGuid().ToString("N");

        first.Save(new(id, [new(id, "first", [], null, null, null, [])]));

        Assert.Throws<IOException>(() => second.Save(new(null, [])));

        Assert.Equal("first", Assert.Single(first.Load()!.Drafts).Text);
    }

    [Fact]
    public async Task FinalSaveErrorSurvivesRefresh()
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore
        {
            FailFinalSave = true
        };

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(Reason.Cancelled);

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        await SendAndFinishAsync(state, messages);

        var presentation = state.Present(state.SelectedChat!);

        Assert.Contains("Disk full", presentation.Status);

        Assert.True(presentation.Message!.RequiresWorkspaceReview);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnterQueuesInOrderAndInterruptKeepsDraft(bool interrupt)
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore();

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(Reason.Completed)
        {
            Pause = new(TaskCreationOptions.RunContinuationsAsynchronously),
            Result = new State(new("test", "answer"), "project", "example", [], [], new(), null, Reason.Completed)
            {
                Outcome = TaskOutcome.Answered
            }
        };

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        await messages.SendOrStopAsync();

        state.Composer = "second";

        await messages.SendOrStopAsync();

        Assert.Empty(state.Composer);

        state.Composer = "third";

        await messages.SendOrStopAsync();

        state.Composer = "draft";

        await FinishQueueAsync(state, messages, runtime, interrupt);

        Assert.Equal("draft", state.Composer);

        var sent = store.Saved!.Messages.Where(message => message.Role == ChatRole.User);

        string[] expected = ["first"];

        if (!interrupt)
        {
            expected = ["first", "second", "third"];
        }

        Assert.Equal(expected, sent.Select(message => message.Text));

        if (interrupt)
        {
            runtime.Pause.SetResult();

            await SendAndFinishAsync(state, messages);

            Assert.Contains(state.Selected!, state.PausedQueues);

            Assert.Equal(2, state.Queue.Count);
        }
    }

    private static async Task FinishQueueAsync(WorkspaceViewModel state, MessageViewModel messages,
        RecordedChatRuntime runtime, bool interrupt)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        state.ConversationChanged += () =>
        {
            bool complete = interrupt || state.SelectedChat!.Messages.Length == 6;

            if (!state.IsRunning && complete)
            {
                finished.TrySetResult();
            }
        };

        if (interrupt)
        {
            messages.Interrupt();
        }
        else
        {
            runtime.Pause!.SetResult();
        }

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task ModelFailureRequestsAConnectionCheckWithoutReplayingThePrompt()
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore();

        store.Continue.SetResult();

        var runtime = new RecordedChatRuntime(Reason.ModelError);

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        int checks = 0;

        state.ProviderCheckRequested += () => checks++;

        await SendAndFinishAsync(state, messages);

        Assert.Equal(1, checks);

        Assert.Equal("first", state.Composer);

        Assert.Equal(2, store.Saved!.Messages.Length);
    }

    private static async Task SendAndFinishAsync(WorkspaceViewModel state, MessageViewModel messages)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        state.ConversationChanged += () =>
        {
            if (!state.IsRunning)
            {
                finished.TrySetResult();
            }
        };

        await messages.SendOrStopAsync();

        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SendRechecksPermissionsAndPreservesEditsDuringSave(bool revoke)
    {
        var projects = new ProjectStore(Path.Combine(_root.FullName, "settings"));

        var project = projects.Add(_root.CreateSubdirectory("project").FullName);

        var store = new PausedChatStore();

        var runtime = new RecordedChatRuntime(Reason.Cancelled);

        var (state, messages) = CreateWorkspace(projects, project, store, runtime);

        var sending = messages.SendOrStopAsync();

        await store.Saving.Task.WaitAsync(TimeSpan.FromSeconds(5));

        state.Composer = "next";

        if (revoke)
        {
            projects.Update(project, project with
            {
                Access = Profile.ReadOnly
            });
        }

        store.Continue.SetResult();

        if (revoke)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => sending);

            Assert.False(runtime.Started);

            Assert.Empty(store.Saved!.Messages);
        }
        else
        {
            await sending;
        }

        Assert.Equal("next", state.Composer);
    }

    private (WorkspaceViewModel, MessageViewModel) CreateWorkspace(ProjectStore projects, WorkspaceProject project,
        PausedChatStore store, RecordedChatRuntime runtime, PausedDialogs? dialogs = null)
    {
        var providers = new ProviderDirectory(new ProviderSettings(_root.FullName));

        var state = new WorkspaceViewModel(project.Folder, new ChatLibrary(store), providers)
        {
            Projects = [project],
            Composer = "first"
        };

        var chat = ChatConversation.Create("Test", project.Folder, "example") with
        {
            Options = providers.Defaults() with
            {
                Model = "example"
            }
        };

        state.Library.Put(chat);

        state.Selected = chat.Id;

        var drafts = new DraftViewModel(state, null!, null!);

        var runs = new RunViewModel(state, drafts, _ => false, projects, runtime);

        var connection = new ConnectionViewModel(state, null!, providers);

        var messages = new MessageViewModel(state, dialogs!, drafts, null!, runs, connection, new ChatAttachmentReader());

        var result = (state, messages);

        return result;
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
