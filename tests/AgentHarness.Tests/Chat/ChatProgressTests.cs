using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatProgressTests
{
    [Fact]
    public void LegacyOptionsAndModelSwitchUseSupportedEffort()
    {
        var options = new ChatModelOptions("openai", "gpt-5.4", "https://api.openai.com/v1", Think: true);

        Assert.Equal("medium", options.SelectedEffort);

        Assert.Equal(ProgressDetail.Standard, options.Progress);

        var high = options with
        {
            Effort = "high"
        };

        Assert.Equal("high", high.SelectedEffort);

        Assert.Equal("automatic", (high with
        {
            Model = "gpt-4o"
        }).SelectedEffort);

        Assert.Equal("on", (high with
        {
            Provider = "ollama",
            Model = "qwen3:8b"
        }).SelectedEffort);

        Assert.Equal("automatic", (high with
        {
            Provider = "anthropic"
        }).SelectedEffort);
    }

    [Fact]
    public void KeepsOptedInCompatibleConnectionsAndAutomaticFallback()
    {
        var options = new ChatModelOptions("compatible", "local", Think: true);

        Assert.Equal("on", options.SelectedEffort);

        Assert.Equal("automatic", new ChatModelOptions("compatible", "local").SelectedEffort);

        Assert.Equal("medium", new ChatModelOptions("ollama", "gpt-oss:20b").SelectedEffort);
    }

    [Fact]
    public void LiveProgressUsesCurrentStepAndFoldsCompletedWork()
    {
        var message = new ChatMessage(ChatRole.Assistant, "")
        {
            Activities = [new("model", "", DateTimeOffset.UtcNow), new("tool", "read_file", DateTimeOffset.UtcNow)],
            Summary = "Checking the project",
            ElapsedSeconds = 12
        };

        Assert.Equal("Running read_file · 12s", ChatProgress.Live(message));

        Assert.Contains("Checking the project", ChatProgress.Details(message));

        Assert.Equal("Worked for 12s · 1 event", ChatProgress.Finished(message with
        {
            Activities = [message.Activities[0]],
            Status = "Completed"
        }));

        Assert.Equal("Worked for 12s · 2 events", ChatProgress.Finished(message with
        {
            Status = "Completed"
        }));

        Assert.Contains("Failed", ChatProgress.Finished(message with
        {
            Status = "Failed · Timeout"
        }));

        Assert.Contains("Cancelled", ChatProgress.Finished(message with
        {
            Status = "Cancelled"
        }));
    }
}
