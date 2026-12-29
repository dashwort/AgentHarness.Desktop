using AgentHarness.Chat.Presentation;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatReadingTests
{
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(950, 1000, true)]
    [InlineData(920, 1000, false)]
    [InlineData(1000, 1000, true)]
    public void FollowsOnlyWhenNearTheEnd(double offset, double extent, bool expected)
    {
        Assert.Equal(expected, ChatReadingPosition.NearEnd(offset, extent));
    }
}
