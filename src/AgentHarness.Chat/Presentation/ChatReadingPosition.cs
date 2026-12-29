
namespace AgentHarness.Chat.Presentation;

/// <summary>Determines when a streaming transcript should follow new content.</summary>
public static class ChatReadingPosition
{
    /// <summary>Checks whether the reader is close enough to the end to follow a stream.</summary>
    public static bool NearEnd(double offset, double scrollableHeight)
    {
        bool near = scrollableHeight - offset < 64;

        return near;
    }
}
