using AgentHarness.Chat.Approval;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatHostTests
{
    [Fact]
    public async Task RunsAnOfflineConversationAndReportsTelemetry()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var workspace = Directory.CreateDirectory(Path.Combine(root.FullName, "workspace"));

            var host = new ChatAgentHost(Path.Combine(root.FullName, "state"), new ApprovalGate(), () => new TurnHandler(false));

            var observer = new ChatEventCollector();

            var chat = ChatConversation.Create("Test", workspace.FullName, "installed") with
            {
                Messages = [new(ChatRole.User, "First"), new(ChatRole.Assistant, "Answer")]
            };

            var result = await host.RunAsync(chat, "Next", new(Model: "installed"), observer);

            Assert.Equal(Reason.Completed, result.Stop);

            Assert.Contains(observer.Events, e => e.Kind == "context");

            Assert.Contains(observer.Events, e => e.Kind == "delta");
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task DirectChatDoesNotNeedPlanOrEvidence()
    {
        var result = await ReplyAsync("Hello");

        Assert.Equal(1, result.Metrics.ModelCalls);

        Assert.Null(result.Plan);

        Assert.Equal("Completed", ChatOutcome.Status(result));
    }

    [Fact]
    public async Task CheckCannotPassFromAnAnswerAlone()
    {
        var result = await ReplyAsync("/check dotnet test\nPlease verify");

        Assert.Equal("dotnet test", Assert.Single(result.Request.Requirements).Command);

        Assert.Equal("Partial", ChatOutcome.Status(result));

        Assert.Contains("dotnet test", new ChatRunState().FinishText(ChatOutcome.Status(result), result));
    }

    [Fact]
    public async Task InterruptedChatKeepsOutstandingChecks()
    {
        var result = await ReplyAsync("/check dotnet test");

        var stopped = result with
        {
            Stop = Reason.TurnLimit
        };

        var text = new ChatRunState().FinishText("TurnLimit", stopped);

        Assert.Contains("TurnLimit", text);

        Assert.Contains("dotnet test", text);
    }

    [Fact]
    public async Task MissingCommandCannotSilentlyBecomeChat()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ReplyAsync("/check"));
    }

    [Fact]
    public async Task TabSeparatedCommandsAreRequiredAsWell()
    {
        var result = await ReplyAsync("/check\tdotnet test\n/check dotnet build\nVerify");

        Assert.Equal(2, result.Request.Requirements.Length);

        Assert.Contains("dotnet build", new ChatRunState().FinishText(ChatOutcome.Status(result), result));
    }

    private static async Task<State> ReplyAsync(string text)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var folder = root.CreateSubdirectory("workspace").FullName;

            var home = root.CreateSubdirectory("state").FullName;

            var host = new ChatAgentHost(home, new ApprovalGate(), () => new TurnHandler(false, direct: true));

            var chat = ChatConversation.Create("Test", folder, "installed");

            var result = await host.RunAsync(chat, text, new(Model: "installed"), new ChatEventCollector());

            return result;
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ProviderWriteRequiresApproval()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var workspace = Directory.CreateDirectory(Path.Combine(root.FullName, "workspace"));

            var gate = new ApprovalGate();

            bool requested = false;

            gate.Requested += pending =>
            {
                requested = true;

                pending.TryResolve(true);
            };

            var host = new ChatAgentHost(Path.Combine(root.FullName, "state"), gate, () => new TurnHandler(true));

            var chat = ChatConversation.Create("Test", workspace.FullName, "installed");

            var result = await host.RunAsync(chat, "Write the requested file", new(Model: "installed")
            {
                Access = Profile.Project,
                ReviewFiles = true
            }, new ChatEventCollector());

            Assert.Equal(Reason.Completed, result.Stop);

            Assert.Equal("Unverified", ChatOutcome.Status(result));

            Assert.True(requested);

            Assert.True(File.Exists(Path.Combine(workspace.FullName, "approved.txt")));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
