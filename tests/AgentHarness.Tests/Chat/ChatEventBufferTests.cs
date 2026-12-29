using AgentHarness.Chat.ConversationState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatEventBufferTests
{
    [Fact]
    public async Task AppliesBackpressureAndPreservesOrder()
    {
        var buffer = new ChatEventBuffer(1);

        await buffer.PublishAsync(new("run", "delta", "first"));

        var waiting = buffer.PublishAsync(new("run", "tool", "second")).AsTask();

        Assert.False(waiting.IsCompleted);

        Assert.True(buffer.TryRead(out var first));

        Assert.Equal("first", first!.Detail);

        await waiting;

        Assert.True(buffer.TryRead(out var second));

        Assert.Equal("second", second!.Detail);
    }
}
