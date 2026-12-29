using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;

namespace AgentHarness.Workspace.Services;

internal interface IChatRuntime
{
    Task<IReadOnlyList<Tool>> AvailableToolsAsync(string folder, ChatModelOptions options);

    IChatSession Create(ApprovalGate gate, Action<string> output, Func<string, CancellationToken, ValueTask> thinking);
}
