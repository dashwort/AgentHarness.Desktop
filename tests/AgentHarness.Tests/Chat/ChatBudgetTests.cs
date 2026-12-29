using AgentHarness.Chat.Models;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatBudgetTests
{
    [Fact]
    public void RunBudgetIsSeparateFromTheContextWindow()
    {
        var options = new ChatModelOptions(Window: 100000, TokenBudget: 500000);

        Assert.Equal(100000, options.CreateLimits().Context);

        Assert.Equal(500000, options.CreateLimits().Tokens);
    }

    [Fact]
    public void RejectsRunBudgetsSmallerThanTheContextWindow()
    {
        var options = new ChatModelOptions(Window: 100000, TokenBudget: 80000);

        Assert.Throws<ArgumentException>(() => options.Validate());
    }
}
