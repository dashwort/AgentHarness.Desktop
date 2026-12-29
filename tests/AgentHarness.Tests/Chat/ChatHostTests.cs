using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Hosting;
using AgentHarness.Chat.Models;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatHostTests
{
    [Fact]
    public async Task RunsAnOfflineConversationAndReportsTelemetry()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var workspace = Directory.CreateDirectory(Path.Combine(root.FullName, "workspace"));

            var host = new ChatAgentHost(Path.Combine(root.FullName, "state"), new ApprovalGate(), () => new TurnHandler(false));

            var observer = new ChatEventCollector();

            var chat = ChatConversation.Create("Test", workspace.FullName, "installed") with
            {
                Messages = [new(ChatRole.User, "First"), new(ChatRole.Assistant, "Answer")]
            };

            var result = await host.RunAsync(chat, "Next", new(Model: "installed"), observer);

            Assert.Equal(Reason.Completed, result.Stop);

            Assert.Contains(observer.Events, e => e.Kind == "context");

            Assert.Contains(observer.Events, e => e.Kind == "delta");
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ProviderWriteRequiresApproval()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var workspace = Directory.CreateDirectory(Path.Combine(root.FullName, "workspace"));

            var gate = new ApprovalGate();

            bool requested = false;

            gate.Requested += pending =>
            {
                requested = true;

                pending.TryResolve(true);
            };

            var host = new ChatAgentHost(Path.Combine(root.FullName, "state"), gate, () => new TurnHandler(true));

            var chat = ChatConversation.Create("Test", workspace.FullName, "installed");

            var result = await host.RunAsync(chat, "Write the requested file", new(Model: "installed")
            {
                Access = Profile.Project,
                ReviewFiles = true
            }, new ChatEventCollector());

            Assert.Equal(Reason.Completed, result.Stop);

            Assert.True(requested);

            Assert.True(File.Exists(Path.Combine(workspace.FullName, "approved.txt")));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
