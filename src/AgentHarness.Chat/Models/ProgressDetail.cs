namespace AgentHarness.Chat.Models;

/// <summary>Controls how much activity appears during a reply.</summary>
public enum ProgressDetail
{
    /// <summary>Show only the current action.</summary>
    Compact,
    /// <summary>Allow expansion of earlier steps.</summary>
    Standard,
    /// <summary>Show all available activity as it arrives.</summary>
    Detailed
}
