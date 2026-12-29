namespace AgentHarness.Chat.Models;

/// <summary>A safe summary of a runtime event displayed in the inspector.</summary>
public record ChatActivity(string Kind, string Detail, DateTimeOffset At);
