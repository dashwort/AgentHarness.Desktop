using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Tests.Models;
using AgentHarness.Workspace.Controllers;
using AgentHarness.Workspace.Services;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class CheckContinuationTests : IDisposable, IChatRuntime
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();
    private int _sessions;

    private string Home => _root.CreateSubdirectory("private").FullName;

    [Fact]
    public async Task MissingCheckSurvivesReloadAndCanBeCompletedExplicitly()
    {
        var workspace = _root.CreateSubdirectory("workspace").FullName;

        var chat = ChatConversation.Create("Test", workspace, "offline") with
        {
            Options = new ChatModelOptions(Model: "offline") { Access = Profile.Project }
        };

        var user = new ChatMessage(ChatRole.User, "/check exit 0\nVerify");

        string id = Guid.NewGuid().ToString("N");

        var providers = new StudioProviders(Home).Directory;

        using var first = new ChatExecution(this, _ => false, () => { }, providers);

        var reply = first.Snapshot(await first.StartAsync(chat, user, id, false));

        Assert.Equal("Partial", reply.Status);

        Assert.Contains("exit 0", reply.Text);

        var store = new ChatStore(_root.CreateSubdirectory("chats").FullName);

        await store.SaveAsync(chat with
        {
            Messages = [user, reply]
        });

        var saved = await store.LoadAsync(chat.Id);

        AssertOnlyLatestReplyCanResume(saved, user, reply);

        using var next = new ChatExecution(this, Dispatch, () => { }, providers);

        var running = next.StartAsync(saved, user, id, true);

        await ApproveCheck(next, running);

        var resumed = next.Snapshot(await running);

        Assert.Equal("Verified", resumed.Status);

        Assert.Equal(id, resumed.SessionId);

        Assert.True(resumed.SessionRevision > reply.SessionRevision);

        Assert.False(ChatProgress.CanResume(resumed));
    }

    private static void AssertOnlyLatestReplyCanResume(ChatConversation saved, ChatMessage user, ChatMessage reply)
    {
        Assert.True(ChatProgress.CanResume(saved.Messages[^1]));

        Assert.False(ChatProgress.CanResume(saved.BranchAt(1).Messages[^1]));

        var later = saved with
        {
            Messages = [user, reply, user]
        };

        Assert.True(ChatProgress.CanResume(saved, 1));

        Assert.False(ChatProgress.CanResume(later, 1));
    }

    private static async Task ApproveCheck(ChatExecution next, Task running)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        while (next.Approval == null && !running.IsCompleted)
        {
            await Task.Delay(10, timeout.Token);
        }

        Assert.Contains("exit 0", Assert.IsType<PendingApproval>(next.Approval).Command);

        Assert.True(next.Approval.TryResolve(true));
    }

    private static bool Dispatch(Action action)
    {
        action();

        return true;
    }

    [Theory]
    [InlineData(Reason.Completed, TaskOutcome.Failed, true)]
    [InlineData(Reason.Completed, TaskOutcome.Verified, false)]
    [InlineData(Reason.Completed, TaskOutcome.Unverified, false)]
    [InlineData(Reason.ActionDenied, TaskOutcome.Blocked, false)]
    [InlineData(Reason.PlanBlocked, TaskOutcome.Blocked, false)]
    public async Task SavedDecisionControlsResumeAvailability(Reason stop, TaskOutcome outcome, bool expected)
    {
        var request = new Request("run", "verify")
        {
            Requirements = [new("exit 0")]
        };

        var runtime = new RecordedChatRuntime(stop)
        {
            Result = new State(request, "project", "model", [], [], new(), Stop: stop) { Outcome = outcome }
        };

        var chat = ChatConversation.Create("Test", _root.FullName, "offline");

        using var run = new ChatExecution(runtime, _ => false, () => { }, new StudioProviders(Home).Directory);

        var reply = run.Snapshot(await run.StartAsync(chat, new(ChatRole.User, request.Objective), request.Id, false));

        Assert.Equal(expected, ChatProgress.CanResume(reply));
    }

    IChatSession IChatRuntime.Create(ApprovalGate gate, Action<string> output, Func<string, CancellationToken, ValueTask> thinking)
    {
        Delta[] responses = [new("Done")];

        if (++_sessions > 1)
        {
            responses = [new(Call: new("create_plan", """{"steps":["Verify"]}""")),
                new(Call: new("run_command", """{"command":"exit 0"}""")), new(Call: new("complete_step")), new("Verified")];
        }

        var host = new ChatAgentHost(Home, gate, () => new RecordedResponses(responses));

        return host;
    }

    public Task<IReadOnlyList<Tool>> AvailableToolsAsync(string folder, ChatModelOptions options)
    {
        throw new NotSupportedException();
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
