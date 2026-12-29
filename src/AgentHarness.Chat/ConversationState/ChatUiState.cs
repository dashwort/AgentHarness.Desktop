namespace AgentHarness.Chat.ConversationState;

/// <summary>Stores the selected conversation and its local editing state.</summary>
public record ChatUiState(string? Selected, ChatDraftSnapshot[] Drafts)
{
    /// <summary>Gets the UI state schema version.</summary>
    public int SchemaVersion { get; init; } = 1;
}
