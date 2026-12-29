using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.WorkspaceState;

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

    public Thickness Indent
    {
        get
        {
            if (IsProject)
            {
                Thickness none = new(0, 0, 0, 0);

                return none;
            }

            Thickness indent = new(15, 0, 0, 0);

            return indent;
        }
    }
}
