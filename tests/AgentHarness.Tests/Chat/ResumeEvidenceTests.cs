using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.Controllers;
using AgentHarness.Workspace.Services;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class ResumeEvidenceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    [Fact]
    public async Task PersistenceFailureRetainsInspectedPendingOperation()
    {
        var checkpoint = new State(new("test", "save"), "project", "model", [], [], new(), new("write_file"))
        {
            Revision = 13,
            PendingOperation = new("unfinished", ToolEffect.Write, "file", null, "Write")
        };

        var runtime = new RecordedChatRuntime(null)
        {
            DispatchTool = true,
            InterruptedState = checkpoint
        };

        var chat = ChatConversation.Create("Test", _root.FullName, "test");

        using var run = new ChatExecution(runtime, _ => false, () => { }, new StudioProviders(_root.FullName).Directory);

        var reply = run.Snapshot(await run.StartAsync(chat, new(ChatRole.User, "save"), "test", false));

        Assert.StartsWith("Failed", reply.Status);

        Assert.True(reply.RequiresWorkspaceReview);

        Assert.Equal(13, reply.SessionRevision);

        Assert.Equal("unfinished", reply.PendingOperationId);
    }

    [Fact]
    public async Task ATransientSaveEventCannotOverrideTheRuntimeDecisionOrClaimAWrite()
    {
        var state = new State(new("test", "read"), "read", "model", [], [], new(), Stop: Reason.ModelError);

        var runtime = new RecordedChatRuntime(Reason.ModelError)
        {
            DispatchTool = true,
            Result = state
        };

        var chat = ChatConversation.Create("Test", _root.FullName, "test");

        using var run = new ChatExecution(runtime, _ => false, () => { }, null!);

        string status = await run.StartAsync(chat, new(ChatRole.User, "read"), "test", false);

        var message = run.Snapshot(status);

        Assert.False(message.RequiresWorkspaceReview);

        Assert.DoesNotContain("Saved", message.Text);

        Assert.DoesNotContain(message.Activities, activity => activity.Kind == "tool_result");
    }

    [Fact]
    public void MergeUsesOperationIdentityAndNeverExposesRawOutput()
    {
        var record = new Evidence(1, "write_file", ToolEffect.Write, "result.txt", ToolResultCode.Success, null, null,
            DateTimeOffset.UtcNow)
        {
            OperationId = "first",
            Display = "Enregistré result.txt",
            ResultText = "private"
        };

        var state = new State(new("test", "save"), "project", "model", [], [], new(), Stop: Reason.ModelError)
        {
            Evidence = [record, record with { OperationId = "second", Action = 2 }]
        };

        var run = new ChatRunState();

        var live = new Event("test", "tool_result", "private") { OperationId = "first" };

        run.Apply(live);

        run.Apply(live);

        run.FinishText("Failed", state);

        string answer = run.FinishText("Failed", state);

        Assert.Equal(["first", "second"], run.Activities.Select(item => item.OperationId));

        Assert.All(run.Activities, item => Assert.Equal(record.Display, item.Detail));

        Assert.Contains(record.Display, answer);

        Assert.DoesNotContain("private", answer);
    }

    [Fact]
    public void LiveNoiseCannotDisplaceRecordedChangesOrPendingInspection()
    {
        var record = new Evidence(1, "write_file", ToolEffect.Write, "result.txt", ToolResultCode.Success, null, null,
            DateTimeOffset.UtcNow.AddHours(-1))
        {
            OperationId = "first",
            Display = "Saved result.txt"
        };

        var state = new State(new("test", "save"), "project", "model", [], [], new(), new("run_command"), Reason.Cancelled)
        {
            Evidence = [record],
            PendingOperation = new("pending", ToolEffect.Command, "private", null, "Command")
        };

        var run = new ChatRunState();

        for (int i = 0; i < 510; i++)
        {
            run.Apply(new("test", "model", ""));
        }

        var text = run.FinishText("Cancelled", state);

        Assert.Contains("Saved result.txt", text);

        Assert.Single(run.Activities, activity => activity.OperationId == "pending");

        Assert.DoesNotContain(run.Activities, activity => activity.Detail.Contains("private"));

        Assert.True(run.Activities.Count <= 500);
    }

    [Fact]
    public async Task SaveCancelResumeAndFailBeforeNextToolRetainsNoticeAndReviewAfterReopening()
    {
        string home = _root.CreateSubdirectory("home").FullName;

        string workspace = _root.CreateSubdirectory("workspace").FullName;

        var store = new ChatStore(_root.CreateSubdirectory("chats").FullName);

        var chat = ChatConversation.Create("Test", workspace, "offline-model") with
        {
            Options = new ChatModelOptions(Model: "offline-model") { Access = Profile.Project, CommandsEnabled = false }
        };

        var user = new ChatMessage(ChatRole.User, "Create result.txt containing ready.");

        string session = Guid.NewGuid().ToString("N");

        var providers = new StudioProviders(home).Directory;

        using var runtime = new InterruptedWriteRuntime(home);

        var first = await CancelAfterSaveAsync(runtime, providers, chat, user, session);

        Assert.Equal("ready", await File.ReadAllTextAsync(Path.Combine(workspace, "result.txt")));

        await store.SaveAsync(chat with
        {
            Messages = [user, first]
        });

        var reopened = await store.LoadAsync(chat.Id);

        using var next = new ChatExecution(runtime, _ => false, () => { }, providers);

        var resumed = next.Snapshot(await next.StartAsync(reopened, user, session, true));

        Assert.StartsWith("Failed", resumed.Status);

        await store.SaveAsync(reopened with
        {
            Messages = [user, resumed]
        });

        var final = await store.LoadAsync(chat.Id);

        AssertSaved(final.Messages[^1]);

        AssertSaved(first);
    }

    private static async Task<ChatMessage> CancelAfterSaveAsync(InterruptedWriteRuntime runtime, IProviderDirectory providers,
        ChatConversation chat, ChatMessage user, string session)
    {
        using var run = new ChatExecution(runtime, _ => false, () => { }, providers);

        var turn = run.StartAsync(chat, user, session, false);

        await runtime.AfterWrite.Task.WaitAsync(TimeSpan.FromSeconds(10));

        run.Cancel();

        var message = run.Snapshot(await turn);

        Assert.Equal("Cancelled", message.Status);

        return message;
    }

    private static void AssertSaved(ChatMessage reply)
    {
        Assert.Single(reply.Activities, item => item.Detail == "Saved result.txt");

        Assert.Single(reply.Text.Split('\n'), line => line == "Saved result.txt");

        Assert.True(reply.RequiresWorkspaceReview);
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
