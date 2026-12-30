using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests.Chat;

internal sealed class InterruptedWriteRuntime(string home) : HttpMessageHandler, IChatRuntime
{
    private int _attempt;

    internal TaskCompletionSource AfterWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IChatSession Create(ApprovalGate gate, Action<string> output, Func<string, CancellationToken, ValueTask> thinking)
    {
        var host = new ChatAgentHost(home, gate, () => this);

        return host;
    }

    public Task<IReadOnlyList<Tool>> AvailableToolsAsync(string folder, ChatModelOptions options)
    {
        throw new NotSupportedException();
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        int attempt = ++_attempt;

        if (attempt == 3)
        {
            AfterWrite.SetResult();

            await Task.Delay(Timeout.Infinite, token);
        }

        string payload = attempt switch
        {
            1 => """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"create_plan","arguments":{"steps":["write_file result.txt"]}}}]},"done":true}""",
            2 => """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"write_file","arguments":{"path":"result.txt","content":"ready"}}}]},"done":true}""",
            _ => throw new InvalidDataException("Synthetic provider failure")
        };

        var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(payload)
        };

        return response;
    }
}
