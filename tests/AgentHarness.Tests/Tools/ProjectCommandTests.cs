using AgentHarness.Chat.Models;
using AgentHarness.Ports.Outbound;
using AgentHarness.Protocol;
using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SessionStorage;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Adapters.Tools;
using AgentHarness.Chat.Approval;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.Application;
using AgentHarness.Domain;
using AgentHarness.Tests.Models;
using Xunit;

namespace AgentHarness.Tests.Tools;

public class ProjectCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private readonly List<HostCommand> _starts = [];
    private readonly ApprovalGate _gate = new();
    private readonly List<PendingApproval> _requests = [];

    public ProjectCommandTests()
    {
        _gate.Requested += _requests.Add;
    }

    private Toolbox Create(bool real = false)
    {

        var policy = new Policy(_root, new(Profile.Project), new ApprovalAdapter(_gate).ConfirmAsync);

        Func<HostCommand, CancellationToken, ValueTask<Output>>? runner = Start;

        if (real)
        {
            runner = null;
        }

        var tools = new Toolbox(_root, new Skills([]), policy, runHost: runner);

        return tools;
    }

    private ValueTask<Output> Start(HostCommand request, CancellationToken token)
    {
        _starts.Add(request);

        var result = ValueTask.FromResult(new Output("ok", ExitCode: 0));

        return result;
    }

    private static Call Command(string text)
    {

        var input = Wire.Encode(new
        {
            command = text,
            approved = true,
            folder = "..",
            shell = "fake"
        });

        Call call = new("run_command", input);

        return call;
    }

    [Fact]
    public async Task FullAccessRunsWithoutReviewAndCanWriteOutsideTheProject()
    {
        var outside = Directory.CreateTempSubdirectory();

        try
        {
            string marker = Path.Combine(outside.FullName, "marker.txt");

            string command = OutsideCommand(marker);

            var policy = new Policy(_root, new(Profile.FullAccess), new ApprovalAdapter(_gate).ConfirmAsync);

            var tools = new Toolbox(_root, new Skills([]), policy);

            var result = await tools.ExecuteAsync(Command(command), default);

            Assert.Equal(0, result.ExitCode);

            Assert.Equal("done", (await File.ReadAllTextAsync(marker)).Trim());

            Assert.Empty(_requests);
        }
        finally
        {
            outside.Delete(true);
        }
    }

    private static string OutsideCommand(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            string escaped = path.Replace("'", "''", StringComparison.Ordinal);

            string command = $"Set-Content -LiteralPath '{escaped}' -Value done";

            return command;
        }

        string quoted = path.Replace("'", "'\\''", StringComparison.Ordinal);

        string result = $"printf done > '{quoted}'";

        return result;
    }

    [Fact]
    public async Task EachLaunchRequiresItsOwnLiveDecision()
    {

        var tools = Create();

        const string text = "echo first\n echo second\u001b";

        var call = Command(text);

        var first = tools.ExecuteAsync(call, default);

        var review = Assert.Single(_requests);

        Assert.Empty(_starts);

        Assert.Equal(text, review.Call.Require("command"));

        Assert.Equal(_root, review.Call.Require("folder"));

        Assert.True(review.TryResolve(true));

        Assert.False((await first).Failed);

        var launched = Assert.Single(_starts);

        Assert.Equal(launched.Review, review.Call);

        Assert.Equal(text, launched.Arguments.Last());

        Assert.Equal(review.Call.Require("shell"), launched.Shell);

        Assert.True(Path.IsPathFullyQualified(launched.Shell));

        Assert.Contains(@"first\n echo second\u001B", review.Command);

        foreach (var next in new[] { call, Command("echo changed") })
        {
            var pending = tools.ExecuteAsync(next, default);

            Assert.False(review.TryResolve(true));

            Assert.NotEqual(review.Call.Require("invocation"), _requests.Last().Call.Require("invocation"));

            Assert.True(_requests.Last().TryResolve(false));

            Assert.True((await pending).Denied);

            Assert.Single(_starts);
        }
    }

    [Fact]
    public async Task DenialStopsTheAgentWithoutRetryingOrLosingEdits()
    {
        string file = Path.Combine(_root, "edited.txt");

        await File.WriteAllTextAsync(file, "changed");

        int reviews = 0;

        var policy = new Policy(_root, new(Profile.Project), (_, _) =>
        {
            reviews++;

            var decision = ValueTask.FromResult(false);

            return decision;
        });

        var box = new Toolbox(_root, new Skills([]), policy, runHost: Start);

        var command = new Call("run_command", """{"command":"echo test"}""");

        var model = RecordedResponses.From([new(Call: command), new(Call: command), new("done")]);

        var runner = new AgentRunner(model, box, new AgentHarness.Tests.Runtime.RunnerStore(), new JsonModelProtocol(), new ContextManager(new JsonModelProtocol()));

        var state = await runner.RunAsync(new("denied", "Verify the change."));

        Assert.Equal(Reason.ActionDenied, state.Stop);

        Assert.Equal(TaskOutcome.Blocked, state.Outcome);

        Assert.Contains("skipped", state.Answer, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(1, reviews);

        Assert.Empty(_starts);

        Assert.Equal("changed", await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task CancellationAndMissingViewFailClosed()
    {
        using var source = new CancellationTokenSource();

        var tools = Create();

        var call = Command("echo test");

        var pending = tools.ExecuteAsync(call, source.Token);

        source.Cancel();

        Assert.False(Assert.Single(_requests).TryResolve(true));

        Assert.True((await pending).Denied);

        _gate.Requested -= _requests.Add;

        Assert.True((await tools.ExecuteAsync(call, default)).Denied);

        Assert.Empty(_starts);
    }

    [Fact]
    public async Task ProjectCannotUseAlternateExecutionPaths()
    {

        var policy = new Policy(_root, new(Profile.Project));

        HostTool extra = new(new("custom", "custom"), (_, _) => throw new InvalidOperationException());

        var tools = new Toolbox(_root, new Skills([]), policy, [extra], runHost: Start);

        foreach (var name in new[] { "run_command", "git_diff", "launch_app", "execute_code", "custom" })
        {
            Assert.DoesNotContain(tools.Tools, t => t.Name == name);

            Assert.True((await tools.ExecuteAsync(new(name), default)).Denied);
        }

        Assert.Empty(_starts);
    }

    [Fact]
    public async Task RegistryAndTaskWrapperRequireLiveApproval()
    {
        var policy = new Policy(_root, new(Profile.Project), new ApprovalAdapter(_gate).ConfirmAsync);

        var tools = new Toolbox(_root, new Skills([]), policy, runHost: Start);

        var registry = new TaskTools(tools, new SessionExtensions(_root));

        Assert.Contains(registry.Tools, t => t.Name == "run_command" && t.Initial);

        Assert.Contains(await new ChatRuntime(Path.GetTempPath()).AvailableToolsAsync(_root, new ChatModelOptions { Access = Profile.Project }), t => t.Name == "run_command" && t.Initial);

        Assert.DoesNotContain(registry.Tools, t => t.Name == "task_run");

        Assert.True((await registry.ExecuteAsync(new("task_run"), default)).Denied);

        Assert.Empty(_requests);

        var pending = registry.ExecuteAsync(Command("echo verify"), default);

        Assert.True(Assert.Single(_requests).TryResolve(false));

        Assert.True((await pending).Denied);

        Assert.Empty(_starts);
    }

    [Fact]
    public async Task ReplacingTheFolderInvalidatesTheRequest()
    {
        var tools = Create();

        var pending = tools.ExecuteAsync(Command("echo test"), default);

        Directory.Delete(_root);

        Assert.True(Assert.Single(_requests).TryResolve(true));

        Assert.True((await pending).Denied);

        Assert.Empty(_starts);
    }

    [Fact]
    public async Task OnlyApprovedShellCreatesMarkerAndReturnsBothStreams()
    {
        var tools = Create(true);

        var call = Command("echo once >> marker.txt\necho success\necho error >&2\nexit 7");

        if (OperatingSystem.IsWindows())
        {
            call = Command("Add-Content marker.txt once\nWrite-Output success\n[Console]::Error.WriteLine('error')\nexit 7");
        }

        string marker = Path.Combine(_root, "marker.txt");

        var first = tools.ExecuteAsync(call, default);

        Assert.False(File.Exists(marker));

        Assert.True(Assert.Single(_requests).TryResolve(false));

        Assert.True((await first).Denied);

        Assert.False(File.Exists(marker));

        var second = tools.ExecuteAsync(call, default);

        Assert.True(_requests.Last().TryResolve(true));

        var result = await second;

        Assert.Equal(7, result.ExitCode);

        Assert.Contains("success", result.Stdout);

        Assert.Contains("error", result.Stderr);

        Assert.Equal(["once"], File.ReadAllLines(marker));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProcessStopsAfterCancellationOrTimeout(bool cancel)
    {
        using var source = new CancellationTokenSource();

        string script = "echo ready > started; sleep 12; echo late > late";

        if (OperatingSystem.IsWindows())
        {
            script = "Set-Content started ready; Start-Sleep -Seconds 12; Set-Content late late";
        }

        var tools = Create();

        var pending = tools.ExecuteAsync(Command(script), default);

        Assert.True(Assert.Single(_requests).TryResolve(true));

        await pending;

        var request = Assert.Single(_starts);

        int timeout = cancel ? 30 : 3;

        var process = Processes.Run(request.Folder, request.Shell, request.Arguments, timeout, source.Token).AsTask();

        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));

        while (!File.Exists(Path.Combine(_root, "started")))
        {
            await Task.Delay(25, limit.Token);
        }

        if (cancel)
        {
            source.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => process.WaitAsync(limit.Token));
        }
        else
        {
            Assert.Contains("timed out", (await process.WaitAsync(limit.Token)).Text);
        }

        Assert.False(File.Exists(Path.Combine(_root, "late")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LosingTheViewInvalidatesAnOpenPrompt(bool reconnect)
    {
        var tools = Create();

        var pending = tools.ExecuteAsync(Command("echo test"), default);

        _gate.Requested -= _requests.Add;

        if (reconnect)
        {
            _gate.Requested += _requests.Add;
        }

        Assert.False(Assert.Single(_requests).TryResolve(true));

        Assert.True((await pending).Denied);

        Assert.Empty(_starts);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }
}
