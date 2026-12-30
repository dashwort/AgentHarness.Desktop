namespace AgentHarness.Workspace.WorkspaceState;

internal record ProjectNavItem(string Workspace, string? ChatId, string Title, string Subtitle, bool Expanded = false, bool Pinned = false)
{
    public override string ToString() => Title;

    internal bool IsProject => ChatId == null;

    public string OpenLabel => "Open chat " + Title;

    public string ActionGlyph => IsProject ? "\uE712" : "\uE74D";

    public string AddVisibility => IsProject ? "Visible" : "Collapsed";

    public string Icon => Pinned ? "\uE718" : "\uE8B7";

    public string Marker => IsProject ? FolderMarker : "\uE8BD";

    private string FolderMarker => Expanded ? "\uE70D" : "\uE76C";

    public string ActionLabel
    {
        get
        {
            if (IsProject)
            {
                return "Manage project";
            }

            return "Delete chat";
        }
    }

    public string Indent
    {
        get
        {
            string margin = IsProject ? "0" : "20,0,0,0";

            return margin;
        }
    }
}
