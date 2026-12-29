namespace AgentHarness.Chat.Presentation;

/// <summary>Describes the pane sizes and overlay behavior for a chat window.</summary>
public record ChatLayout(double SidebarWidth, double InspectorWidth, bool SidebarOverlay, bool InspectorOverlay)
{
    /// <summary>Returns the reference layout for a window width in logical pixels.</summary>
    public static ChatLayout ForWidth(double width)
    {
        ChatLayout layout;

        if (width <= 610)
        {
            layout = new(235, 290, true, true);
        }
        else if (width <= 850)
        {
            layout = new(195, 290, false, true);
        }
        else if (width <= 1050)
        {
            layout = new(195, 250, false, false);
        }
        else
        {
            layout = new(244, 295, false, false);
        }

        return layout;
    }
}
