using AgentHarness.Composition;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Workspace.Services;

namespace AgentHarness.StudioAdapters.Hosting;

internal sealed class ChatRuntime(string home) : IChatRuntime
{
    public async Task<IReadOnlyList<Tool>> AvailableToolsAsync(string folder, ChatModelOptions options)
    {
        var runtime = ChatAgentHost.Configure(folder, home, options, null, null);

        var tools = await new RuntimeFactory(runtime).ListToolsAsync(default);

        return tools;
    }

    public IChatSession Create(ApprovalGate gate, Action<string> output, Func<string, CancellationToken, ValueTask> thinking)
    {
        var host = new ChatAgentHost(home, gate)
        {
            OnCommandOutput = output,
            OnThinking = thinking
        };

        return host;
    }
}
