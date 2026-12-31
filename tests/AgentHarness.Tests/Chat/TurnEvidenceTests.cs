using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.Controllers;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class TurnEvidenceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory();

    [Fact]
    public async Task FollowUpCanFindOriginalRefundSourcesBeyondRecentActivity()
    {
        var ledger = Action(1, "read_file", "ledger.csv") with
        {
            ResultText = "MINT credit 1000, refund 02 678"
        };

        var rules = Action(2, "read_file", "rules.txt") with
        {
            ResultText = "Refunds subtract"
        };

        var reads = Enumerable.Range(3, 8).Select(i => Action(i, "read_file", "report.txt"));

        var reply = await ReopenAsync(Reason.Completed, [ledger, rules, .. reads]);

        var history = ChatOutcome.ForHistory(reply);

        Assert.Contains("ledger.csv", history);

        Assert.Contains("rules.txt", history);

        Assert.Contains("reread", history, StringComparison.OrdinalIgnoreCase);

        Assert.DoesNotContain("refund 02 678", history);

        Assert.DoesNotContain("Refunds subtract", history);
    }

    [Fact]
    public async Task ReadbacksExplainUnverifiedWithoutPromotingTheOutcome()
    {
        var reply = await ReopenAsync(Reason.Completed,
            [Action(1, "edit_file", "./a", ToolEffect.Write), Action(2, "write_file", "b", ToolEffect.Write),
             Action(3, "read_file", "a"), Action(4, "read_file", "b")]);

        Assert.Equal("Unverified", reply.Status);

        Assert.Contains("no independent check", ChatProgress.Finished(reply), StringComparison.OrdinalIgnoreCase);

        Assert.Contains("2 files", ChatProgress.Details(reply));
    }

    [Theory]
    [InlineData(ToolEffect.Inspect, false)]
    [InlineData(ToolEffect.Unknown, true)]
    [InlineData(ToolEffect.Write, true)]
    [InlineData(ToolEffect.Command, true)]
    public async Task ResumeReviewAfterReopeningUsesRecordedEffects(ToolEffect effect, bool review)
    {
        var reply = await ReopenAsync(Reason.Cancelled, [Action(1, "list_directory", ".", effect)]);

        Assert.True(ChatProgress.CanResume(reply));

        Assert.Equal(review, ChatProgress.NeedsResumeReview(reply));
    }

    private async Task<ChatMessage> ReopenAsync(Reason reason, Evidence[] evidence)
    {
        var state = new State(new("test", "request"), "project", "example", [], [], new(), Stop: reason)
        {
            Revision = 7,
            Evidence = [.. evidence],
            Outcome = TaskOutcome.Unverified,
            Answer = "MINT 322 TOTAL 1857"
        };

        var runtime = new RecordedChatRuntime(reason) { Result = state };

        var chat = ChatConversation.Create("Test", _root.FullName, "example");

        using var run = new ChatExecution(runtime, _ => false, () => { }, null!);

        var user = new ChatMessage(ChatRole.User, "request");

        var result = run.Snapshot(await run.StartAsync(chat, user, "test", false));

        await new ChatStore(_root.FullName).SaveAsync(chat with
        {
            Messages = [user, result]
        });

        var saved = await new ChatStore(_root.FullName).LoadAsync(chat.Id);

        var message = saved.Messages[^1];

        return message;
    }

    private static Evidence Action(int id, string tool, string path, ToolEffect effect = ToolEffect.Inspect)
    {
        var record = new Evidence(id, tool, effect, path, ToolResultCode.Success, null, null, DateTimeOffset.UtcNow)
        {
            OperationId = id.ToString()
        };

        return record;
    }

    public void Dispose()
    {
        _root.Delete(true);
    }
}
