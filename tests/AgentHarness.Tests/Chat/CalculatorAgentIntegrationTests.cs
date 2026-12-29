using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Hosting;
using AgentHarness.Chat.Models;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class CalculatorAgentIntegrationTests
{
    [Fact]
    public async Task CreatesCalculatorWithAutomaticApprovalAndAllTools()
    {
        string? root = Environment.GetEnvironmentVariable("AGENTHARNESS_CALCULATOR_TEST_ROOT");

        if (string.IsNullOrWhiteSpace(root))
        {
            return;
        }

        string folder = Directory.CreateDirectory(Path.Combine(root, "workspace")).FullName;

        string home = Directory.CreateDirectory(Path.Combine(root, "state")).FullName;

        var gate = new ApprovalGate();

        int approvals = 0;

        gate.Requested += pending =>
        {
            approvals++;

            pending.TryResolve(false);
        };

        var options = new ChatModelOptions("ollama", "qwen3:8b", "http://localhost:11434")
        {
            Access = Profile.FullAccess,
            EnabledTools = null,
            TokenBudget = 50000
        };

        var chat = ChatConversation.Create("Calculator test", folder, options.Model) with
        {
            Options = options
        };

        var observer = new FileObserver(Path.Combine(root, "events.txt"));

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8));

        var result = await new ChatAgentHost(home, gate).RunAsync(chat,
            "Create a simple Python calculator in this folder. Implement add, subtract, multiply and divide in calculator.py. " +
            "Add unittest tests in test_calculator.py, including division by zero. Run the tests and fix any failures.",
            options, observer, timeout.Token);

        File.WriteAllText(Path.Combine(root, "result.txt"), result.Stop + Environment.NewLine + result.Answer);

        Assert.Equal(0, approvals);

        Assert.Equal(Reason.Completed, result.Stop);

        Assert.True(File.Exists(Path.Combine(folder, "calculator.py")));

        Assert.True(File.Exists(Path.Combine(folder, "test_calculator.py")));
    }

}
