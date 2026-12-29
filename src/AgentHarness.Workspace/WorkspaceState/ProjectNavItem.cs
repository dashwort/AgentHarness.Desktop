namespace AgentHarness.Workspace.WorkspaceState;

internal record ProjectNavItem(string Workspace, string? ChatId, string Title, string Subtitle)
{
    internal bool IsProject => ChatId == null;

    public string DeleteLabel
    {
        get
        {
            if (IsProject)
            {
                return "Delete project";
            }

            return "Delete chat";
        }
    }

    public string Indent
    {
        get
        {
            string margin = IsProject ? "0" : "15,0,0,0";

            return margin;
        }
    }
}
