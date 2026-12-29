namespace AgentHarness.Chat.Presentation;

/// <summary>A proposed change shown before a permission decision.</summary>
public record ChatDiff(string Path, string Old, string New);
