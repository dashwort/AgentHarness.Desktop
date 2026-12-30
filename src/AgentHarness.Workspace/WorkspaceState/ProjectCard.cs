namespace AgentHarness.Workspace.WorkspaceState;

internal record ProjectCard(ProjectNavItem Project, IReadOnlyList<ProjectNavItem> Chats, bool Archived)
{
    public override string ToString() => Project.Title;

    public string Action => Archived ? "Restore" : "New chat";

    public string ManageVisibility => Archived ? "Collapsed" : "Visible";
}
