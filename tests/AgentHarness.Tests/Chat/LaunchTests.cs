using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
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

    [Theory]
    [InlineData(Reason.RepeatedAction, "Stopped a repeated action.")]
    [InlineData(Reason.OutputLimit, "The model reached its reply limit. Earlier steps may have run. Check progress before asking for a smaller next step.")]
    public void ToolJsonIsNotAnAnswerAndFailuresKeepEvidence(Reason reason, string expected)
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

        var state = new State(new("run", "write"), "project", "model", [], [], new(), Stop: reason)
        {
            Evidence =
            [
                new(1, "write_file", ToolEffect.Write, "calculator.py", ToolResultCode.Success, null, null, DateTimeOffset.UtcNow)
                {
                    OperationId = "first",
                    Display = "Saved calculator.py"
                },
                new(2, "run_command", ToolEffect.Command, null, ToolResultCode.Denied, null, null, DateTimeOffset.UtcNow)
                {
                    OperationId = "second",
                    Display = "Blocked python calculator.py: managed commands only"
                }
            ]
        };

        string status = ChatOutcome.Status(state);

        Assert.Equal(reason.ToString(), status);

        var text = run.FinishText(status, state);

        Assert.StartsWith(expected, text);

        Assert.Contains("Saved calculator.py", text);

        Assert.Contains("Blocked python calculator.py", text);

        Assert.DoesNotContain("search_tools", text);
    }

    [Fact]
    public void CompletedJsonExampleIsOrdinaryChatContent()
    {
        const string example = """{"name":"read_file","arguments":{"path":"example"}}""";

        var prior = new ChatMessage(ChatRole.Assistant, example)
        {
            Status = "Completed"
        };

        Assert.Equal(example, ChatOutcome.ForHistory(prior));

        var state = new State(new("example", "Show tool syntax"), "read", "model", [], [], new(), Answer: example);

        Assert.Equal(example, new ChatRunState().FinishText("Completed", state));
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

        var state = new State(new("test", "start"), "read", "model", [], [], new(), Answer: answer);

        Assert.Equal(answer, new ChatRunState().FinishText("Completed", state));
    }
}

