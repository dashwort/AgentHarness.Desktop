namespace AgentHarness.Workspace.WorkspaceState;

internal sealed class ChatDraft
{
    internal double? ScrollOffset
    {
        get; set;
    }

    internal HashSet<string> Expanded { get; } = [];

    internal string Text { get; set; } = "";

    internal List<string> Files { get; } = [];

    internal string? AttachmentSnapshot
    {
        get; set;
    }

    internal int? Editing
    {
        get; set;
    }
}
