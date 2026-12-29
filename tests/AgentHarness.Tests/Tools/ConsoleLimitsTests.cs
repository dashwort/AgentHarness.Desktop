using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Chat.Models;
using Xunit;

namespace AgentHarness.Tests.Tools;

public class ConsoleLimitsTests
{
    [Fact]
    public void ConfiguredLimitsAreValidated()
    {
        var options = new ChatModelOptions { RunMinutes = 17, CommandMinutes = 7 };

        Assert.Equal(1020, options.CreateLimits().Seconds);

        Assert.Throws<ArgumentException>(() => (options with { CommandMinutes = 0 }).CreateLimits());

        Assert.Throws<ArgumentException>(() => (options with { RunMinutes = int.MaxValue }).CreateLimits());
    }

    [Fact]
    public void StudioDefaultsAllowLongBuilds()
    {
        Assert.Equal(3600, new ChatModelOptions().CreateLimits().Seconds);
    }
}
