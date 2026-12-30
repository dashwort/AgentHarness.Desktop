using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests.Chat;

internal sealed class RecordedChatRuntime(Reason? stop) : IChatRuntime, IChatSession
{
    internal TaskCompletionSource? Pause
    {
        get; init;
    }

    internal bool DispatchTool
    {
        get; init;
    }

    internal State? Result
    {
        get; init;
    }

    public State? InterruptedState
    {
        get; init;
    }

    internal bool Started
    {
        get; private set;
    }

    public IChatSession Create(ApprovalGate gate, Action<string> output, Func<string, CancellationToken, ValueTask> thinking)
    {
        return this;
    }

    public Task<IReadOnlyList<Tool>> AvailableToolsAsync(string folder, ChatModelOptions options)
    {
        throw new NotSupportedException();
    }

    public async Task<State> RunSessionAsync(ChatConversation chat, ChatMessage objective, ChatModelOptions options,
        IExecutionObserver observer, string sessionId, bool resume, CancellationToken token)
    {
        Started = true;

        if (Pause != null)
        {
            await Pause.Task.WaitAsync(token);
        }

        if (DispatchTool)
        {
            await observer.ObserveAsync(new(sessionId, "tool", "write_file"), token);

            if (stop == null)
            {
                throw new IOException("Could not persist tool outcome");
            }

            await observer.ObserveAsync(new(sessionId, "tool_result", "Saved file"), token);
        }

        Call? pending = null;

        Operation? operation = null;

        if (stop is Reason.Cancelled or Reason.TimeLimit)
        {
            pending = new("write_file");

            operation = new("write-7", ToolEffect.Write, "file", null, "write");
        }

        System.Collections.Immutable.ImmutableArray<Evidence> evidence = [];

        if (DispatchTool)
        {
            evidence = [Write()];
        }

        var result = Result ?? new State(new("test", objective.Text), "project", "example", [], [], new(), pending, stop)
        {
            Revision = 7,
            PendingOperation = operation,
            Evidence = evidence,
            Outcome = stop == Reason.Completed ? TaskOutcome.Failed : null
        };

        return result;
    }

    private static Evidence Write()
    {
        var record = new Evidence(1, "write_file", ToolEffect.Write, "file", ToolResultCode.Success, null, null,
            DateTimeOffset.UtcNow)
        {
            OperationId = "write-1",
            Display = "Saved file"
        };

        return record;
    }
}
