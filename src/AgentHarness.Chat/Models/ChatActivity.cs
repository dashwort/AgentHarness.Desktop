namespace AgentHarness.Chat.Models;

/// <summary>A safe summary of a runtime event displayed in the inspector.</summary>
public record ChatActivity(string Kind, string Detail, DateTimeOffset At)
{
    /// <summary>Gets the runtime identity shared by a tool and its observation.</summary>
    public string? OperationId
    {
        get; init;
    }

    /// <summary>Gets whether the runtime recorded this change as a successful file save.</summary>
    public bool FileSaved
    {
        get; init;
    }
}
