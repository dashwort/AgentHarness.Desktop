using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SessionStorage;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Adapters.Tools;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Tests.Chat;
using AgentHarness.Tests.Models;
using System.Text.Json;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;
using Xunit;

namespace AgentHarness.Tests.Tools;

public class ToolAccessTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private readonly List<Call> _requests = [];

    private ValueTask<bool> Confirm(Call call, CancellationToken token)
    {
        _requests.Add(call);

        var approval = ValueTask.FromResult(true);

        return approval;
    }

    private Toolbox Create(Policy policy, IEnumerable<string>? enabled = null)
    {
        HostTool custom = new(new("custom", "secret handler"), (_, _) => throw new InvalidOperationException());

        var tools = new Toolbox(_root, new Skills([]), policy,
            [custom], enabledTools: enabled);

        return tools;
    }

    [Fact]
    public async Task FullAccessUsesTheClockWithoutAPlanOrApproval()
    {
        var gate = new ApprovalGate();

        gate.Requested += _ => throw new InvalidOperationException();

        using var handler = new SequenceHandler(
            """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"run_command","arguments":{"command":"date"}}}]},"done":true}""",
            """{"message":{"role":"assistant","content":"ok"},"done":true}""");

        var host = new ChatAgentHost(Path.Combine(_root, "state"), gate, () => handler);

        var folder = Directory.CreateDirectory(Path.Combine(_root, "project")).FullName;

        var chat = ChatConversation.Create("test", folder, "installed");

        var options = new ChatModelOptions(Model: "installed")
        {
            Access = Profile.FullAccess,
            EnabledTools = ["run_command"]
        };

        var state = await host.RunAsync(chat, "What time is it?", options, new ChatEventCollector());

        var action = Assert.Single(state.Evidence);

        Assert.Equal("run_command", action.Tool);

        Assert.Equal(0, action.ExitCode);

        Assert.Null(state.Plan);

        Assert.Equal(Reason.Completed, state.Stop);

        Assert.Contains("Commands run without user approval", handler.Requests[0]);
    }

    [Fact]
    public async Task ReadOnlyPickerMatchesPolicy()
    {
        var policy = new Policy(_root, new(Profile.ReadOnly), Confirm);

        var tools = Create(policy);

        var picker = await new ChatRuntime(Path.GetTempPath()).AvailableToolsAsync(_root, new ChatModelOptions { Access = Profile.ReadOnly });

        var extensions = new SessionExtensions(Path.Combine(_root, "preview"));

        var catalog = new TaskTools(tools, extensions);

        Assert.Equal(catalog.Tools, picker);

        Assert.DoesNotContain(picker, tool => tool.Effect is ToolEffect.Write or ToolEffect.Command);
    }

    [Theory]
    [InlineData(Profile.Project, true)]
    [InlineData(Profile.Project, false)]
    [InlineData(Profile.ReadOnly, true)]
    [InlineData(Profile.ReadOnly, false)]
    public async Task DesktopSendsOnlySelectedPermittedTools(Profile access, bool view)
    {
        var gate = new ApprovalGate();

        if (view)
        {
            gate.Requested += _ => throw new InvalidOperationException();
        }

        using var handler = new SequenceHandler(
            """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"create_plan","arguments":{"steps":["list_directory ."]}}}]},"done":true}""",
            """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"list_directory","arguments":{"path":"."}}}]},"done":true}""",
            """{"message":{"role":"assistant","content":"ok"},"done":true}""");

        var host = new ChatAgentHost(Path.Combine(_root, "state"), gate, () => handler);

        var folder = Directory.CreateDirectory(Path.Combine(_root, "project")).FullName;

        var chat = ChatConversation.Create("test", folder, "installed");

        var options = new ChatModelOptions(Model: "installed")
        {
            Access = access,
            EnabledTools = ["run_command", "list_directory", "custom"]
        };

        await host.RunAsync(chat, "Inspect", options, new ChatEventCollector());

        Assert.Equal(3, handler.Requests.Count);

        var request = handler.Requests[1];

        using var json = JsonDocument.Parse(request);

        var names = json.RootElement.GetProperty("tools").EnumerateArray().Select(ToolName);

        string[] expected = ["list_directory", "amend_plan", "block_plan"];

        if (access == Profile.Project && view)
        {
            expected = ["list_directory", "run_command", "amend_plan", "block_plan"];
        }

        Assert.Equal(expected, names);

        using var initial = JsonDocument.Parse(handler.Requests[0]);

        Assert.Equal(expected.Take(expected.Length - 2).Append("create_plan"), initial.RootElement.GetProperty("tools").EnumerateArray().Select(ToolName));

        using var review = JsonDocument.Parse(handler.Requests[2]);

        Assert.Equal(["amend_plan", "block_plan", "list_directory"], review.RootElement.GetProperty("tools").EnumerateArray().Select(ToolName));

        Assert.DoesNotContain("search_tools", request);
    }

    private static string ToolName(JsonElement definition)
    {
        if (definition.TryGetProperty("function", out var function))
        {
            definition = function;
        }

        var name = definition.GetProperty("name").GetString()!;

        return name;
    }

    public void Dispose()
    {
        Directory.Delete(_root, true);
    }
}
