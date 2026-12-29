using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests.Chat;

internal sealed class RecordedChatRuntime(Reason? stop) : IChatRuntime, IChatSession
{
    internal bool DispatchTool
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

        if (stop is Reason.Cancelled or Reason.TimeLimit)
        {
            pending = new("write_file");
        }

        var result = new State(new("test", objective.Text), "project", "example", [], [], new(), pending, stop)
        {
            Outcome = stop == Reason.Completed ? TaskOutcome.Failed : null
        };

        return result;
    }
}
