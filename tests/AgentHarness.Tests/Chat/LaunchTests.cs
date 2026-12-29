using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Hosting;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class LaunchTests
{
    [Theory]
    [InlineData(Reason.Cancelled, "Cancelled")]
    [InlineData(Reason.TimeLimit, "Run timed out")]
    public void InterruptedCommandKeepsReasonAndWorkspaceWarning(Reason reason, string expected)
    {
        string status = ChatOutcome.PendingStatus(reason);

        Assert.StartsWith(expected, status);

        Assert.Contains("inspect workspace", status);
    }

    [Fact]
    public void ToolJsonIsNotAnAnswerAndFailuresKeepEvidence()
    {
        var run = new ChatRunState();

        run.Apply(new("run", "delta", """{"name":"search_tools","arguments":{}}"""));

        run.Apply(new("run", "tool", "search_tools"));

        Assert.Empty(run.Text);

        run.Apply(new("run", "tool_result", "write_file")
        {
            Display = "Saved calculator.py"
        });

        run.Apply(new("run", "tool_error", "run_command")
        {
            Display = "Blocked python calculator.py: managed commands only"
        });

        var text = run.FinishText("RepeatedAction", "");

        Assert.Contains("Saved calculator.py", text);

        Assert.Contains("Blocked python calculator.py", text);

        Assert.DoesNotContain("search_tools", text);
    }

    [Fact]
    public void PreserveAssistantReportAlongsideRecordedEvidence()
    {
        const string answer = "I started the launcher. Window unverified. Calculation returned 8.";

        var prior = new ChatMessage(ChatRole.Assistant, answer)
        {
            Activities = [new("tool_result", "Finished run_command", DateTimeOffset.UtcNow)]
        };

        Assert.Contains(answer, ChatOutcome.ForHistory(prior));

        Assert.Contains("Finished run_command", ChatOutcome.ForHistory(prior));

        Assert.Equal(answer, new ChatRunState().FinishText("Completed", answer));
    }
}

