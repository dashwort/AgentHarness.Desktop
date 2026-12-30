using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ProjectLibraryViewModel(WorkspaceViewModel state, IProjectStore projects, DraftViewModel drafts)
{
    private readonly HashSet<string> _collapsed = [];

    internal bool Visible
    {
        get; private set;
    }

    internal bool Archived
    {
        get; private set;
    }

    internal void Show(bool archived = false)
    {
        Visible = true;

        Archived = archived;

        state.RefreshList();
    }

    internal void Open(string folder)
    {
        Visible = false;

        Archived = false;

        _collapsed.Remove(folder);
    }

    internal void Toggle(string folder)
    {
        if (!_collapsed.Add(folder))
        {
            _collapsed.Remove(folder);
        }

        state.RefreshList();
    }

    internal void Change(WorkspaceProject expected, WorkspaceProject updated)
    {
        bool archiving = updated.Archived && !expected.Archived;

        if (archiving && state.Runs.Keys.Any(id => WorkspaceProject.SameFolder(state.Library.Get(id).Workspace, expected.Folder)))
        {
            throw new InvalidOperationException("Stop active chats before archiving this project.");
        }

        projects.Update(expected, updated);

        state.Projects = projects.Load();

        if (archiving && state.Selected != null && WorkspaceProject.SameFolder(state.Workspace, expected.Folder))
        {
            drafts.StoreDraft();

            drafts.MarkUiChanged();

            state.Selected = null;

            state.Composer = "";

            state.Clear();

            Show();

            return;
        }

        if (expected.Archived && !updated.Archived)
        {
            _collapsed.Remove(updated.Folder);

            Show();

            return;
        }

        state.RefreshList();
    }

    internal IReadOnlyList<ProjectCard> Cards(string query)
    {
        var cards = new List<ProjectCard>();

        var chats = new List<ProjectNavItem>();

        foreach (var item in Items(query, Archived, true))
        {
            if (item.IsProject)
            {
                chats = [];

                cards.Add(new(item, chats, Archived));
            }
            else
            {
                chats.Add(item);
            }
        }

        return cards;
    }

    internal IReadOnlyList<ProjectNavItem> Items(string query, bool archived, bool expand)
    {
        var items = new List<ProjectNavItem>();

        foreach (var project in state.Projects.Where(p => p.Archived == archived).OrderByDescending(p => p.Pinned))
        {
            AddProject(items, project, query, expand);
        }

        return items;
    }

    private void AddProject(List<ProjectNavItem> items, WorkspaceProject project, string query, bool expand)
    {
        string name = Name(project);

        bool matches = name.Contains(query, StringComparison.OrdinalIgnoreCase) || project.Folder.Contains(query, StringComparison.OrdinalIgnoreCase);

        var chats = state.Library.All.Where(c => WorkspaceProject.SameFolder(c.Workspace, project.Folder));

        var visible = chats.Where(c => matches || c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

        if (!matches && visible.Length == 0)
        {
            return;
        }

        bool open = expand || query.Length > 0 || !_collapsed.Contains(project.Folder);

        items.Add(new(project.Folder, null, name, project.Folder, open, project.Pinned));

        if (!open || project.Archived)
        {
            return;
        }

        foreach (var chat in visible)
        {
            items.Add(new(project.Folder, chat.Id, chat.Title, ConversationLabels.ModelName(chat, state.Providers)));
        }
    }

    internal static string Name(WorkspaceProject project)
    {
        if (!string.IsNullOrWhiteSpace(project.DisplayName))
        {
            return project.DisplayName;
        }

        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project.Folder));

        if (name.Length == 0)
        {
            return project.Folder;
        }

        return name;
    }
}
