using AgentHarness.Protocol;
using AgentHarness.Application;
using AgentHarness.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatContextTests
{
    [Fact]
    public void IncludesPriorTurnsBeforeTheNewObjective()
    {
        var request = new Request("run", "Second question") with
        {
            Conversation = [new("user", "First question"), new("assistant", "First answer")]
        };

        var state = new State(request, "read only", "recorded", [], [], new());

        var context = new ContextManager(new JsonModelProtocol()).Build(state, [], 32768);

        Assert.Equal(new[] { "First question", "First answer", "Second question" },
            context.Input.Messages.Skip(1).Select(message => message.Text));
    }

    [Fact]
    public void PreservesToolPairsAfterConversation()
    {
        var request = new Request("run", "Next") with
        {
            Conversation = [new("user", "Earlier"), new("assistant", "Answer")]
        };

        var history = new[] { new Message("assistant", "call"), new Message("user", "result") };

        var state = new State(request, "read only", "recorded", [.. history], [], new());

        var context = new ContextManager(new JsonModelProtocol()).Build(state, [], 32768);

        Assert.Equal(new[] { "Earlier", "Answer", "Next", "call", "result" },
            context.Input.Messages.Skip(1).Take(5).Select(message => message.Text));
    }
}
