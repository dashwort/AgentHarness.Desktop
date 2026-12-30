using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Workspace.Services;

internal interface IChatSession
{
    State? InterruptedState
    {
        get;
    }

    Task<State> RunSessionAsync(ChatConversation chat, ChatMessage objective, ChatModelOptions options,
        IExecutionObserver observer, string sessionId, bool resume, CancellationToken token);
}
