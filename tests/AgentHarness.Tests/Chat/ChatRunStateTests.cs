using AgentHarness.Chat.Models;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatRunStateTests
{
    [Fact]
    public void RetryDiscardsPartialTextAndKeepsNewResponse()
    {
        var run = new ChatRunState();

        run.Apply(new("id", "delta", "old"));

        run.Apply(new("id", "retry", "IOException"));

        run.Apply(new("id", "delta", "new"));

        Assert.Equal("new", run.Text);

        Assert.Contains(run.Activities, item => item.Kind == "retry");
    }

    [Fact]
    public void TracksContextUsageAndUnavailableCounts()
    {
        var run = new ChatRunState();

        run.Apply(new("id", "context")
        {
            Context = new(120, 1000, 100, false)
        });

        run.Apply(new("id", "usage")
        {
            Metrics = new(InputTokens: 120),
            ReportedInput = null
        });

        Assert.Equal(120, run.Context!.EstimatedTokens);

        Assert.Null(run.ReportedInput);

        Assert.Equal(120, run.Metrics!.InputTokens);
    }
}
