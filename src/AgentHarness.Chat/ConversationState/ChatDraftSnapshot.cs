namespace AgentHarness.Chat.ConversationState;

/// <summary>A saved composer draft and reading position for one conversation.</summary>
public record ChatDraftSnapshot(string Id, string Text, string[] Files, string? AttachmentContent,
    int? Editing, double? ScrollOffset, string[] Expanded);
