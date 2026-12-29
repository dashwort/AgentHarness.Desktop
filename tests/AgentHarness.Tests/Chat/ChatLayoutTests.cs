using AgentHarness.Chat.Presentation;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatLayoutTests
{
    [Theory]
    [InlineData(1200, 244, 295, false, false)]
    [InlineData(1050, 195, 250, false, false)]
    [InlineData(851, 195, 250, false, false)]
    [InlineData(850, 195, 290, false, true)]
    [InlineData(610, 235, 290, true, true)]
    public void UsesReferencePaneWidths(double width, double sidebar, double inspector, bool sidebarOverlay,
        bool inspectorOverlay)
    {
        var layout = ChatLayout.ForWidth(width);

        Assert.Equal(sidebar, layout.SidebarWidth);

        Assert.Equal(inspector, layout.InspectorWidth);

        Assert.Equal(sidebarOverlay, layout.SidebarOverlay);

        Assert.Equal(inspectorOverlay, layout.InspectorOverlay);
    }
}
