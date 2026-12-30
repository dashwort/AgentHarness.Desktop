using System.Text.Json;
using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class NavigationViewModel(WorkspaceViewModel state, IProjectStore projects, IWorkspaceDialogs dialogs,
    DraftViewModel drafts, ConnectionViewModel connections)
{
    internal async Task InitializeAsync()
    {
        await state.Library.LoadAsync();

        await LoadProjectsAsync();

        var preferences = await drafts.RestoreUiStateAsync();

        state.Selected = preferences?.Selected;

        if (state.Selected == null || !state.Library.All.Any(chat => chat.Id == state.Selected))
        {
            state.Selected = state.Library.All.FirstOrDefault()?.Id;
        }

        if (state.Selected == null && state.Projects.Length > 0)
        {
            state.Workspace = state.Projects[0].Folder;

            await NewAsync();
        }
        else if (state.Selected == null)
        {
            state.RefreshList();

            state.Clear();
        }
        else
        {
            state.Workspace = state.Library.Get(state.Selected).Workspace;

            state.RefreshList();

            drafts.RestoreDraft();

            state.Refresh();

            _ = connections.CheckSelectionAsync();
        }

        if (state.Library.Warnings.Count > 0)
        {
            state.Report("Some saved conversations could not be opened.");
        }

        if (!drafts.CanSave)
        {
            state.Report("Draft recovery failed. The original draft state has been preserved.");
        }
    }

    private async Task<bool> LoadProjectsAsync()
    {
        try
        {
            state.Projects = projects.Load();

            return true;
        }
        catch (Exception error) when (IsProjectLoadError(error))
        {
            state.Projects = [];

            bool reset = await dialogs.ConfirmAsync("Recover project settings?",
                "Project settings could not be opened. Back up the original and start a new project list? Existing folders and chats will remain on disk.",
                "Back up and reset");

            if (reset)
            {
                try
                {
                    projects.ResetInvalidSettings();

                    state.Projects = projects.Load();

                    state.Report("Project settings were backed up.");

                    return true;
                }
                catch (Exception recoveryError) when (IsProjectLoadError(recoveryError))
                {
                    state.Report("Project recovery failed. Original settings were preserved. " + recoveryError.Message);
                }
            }
            else
            {
                state.Report("Project settings could not be opened. Choose New project to retry recovery.");
            }

            return false;
        }
    }

    private static bool IsProjectLoadError(Exception error)
    {
        bool invalid = error switch
        {
            InvalidDataException or IOException => true,
            UnauthorizedAccessException => true,
            JsonException or KeyNotFoundException => true,
            InvalidOperationException or FormatException => true,
            _ => false
        };

        return invalid;
    }

    internal void Filter()
    {
        if (state.Selected == null || state.Refreshing)
        {
            return;
        }

        state.RefreshList();
    }

    internal async Task SelectAsync(ProjectNavItem nav)
    {
        if (state.Refreshing)
        {
            return;
        }

        if (nav.IsProject)
        {
            var first = state.Library.All.FirstOrDefault(chat => WorkspaceProject.SameFolder(chat.Workspace, nav.Workspace));

            if (first == null)
            {
                drafts.StoreDraft();

                state.Workspace = nav.Workspace;

                state.Selected = null;

                await NewAsync();

                return;
            }

            nav = nav with
            {
                ChatId = first.Id
            };
        }

        if (nav.ChatId == state.Selected || nav.ChatId == null)
        {
            state.RefreshList();

            return;
        }

        var chat = state.Library.Get(nav.ChatId);

        drafts.StoreDraft();

        drafts.MarkUiChanged();

        state.Selected = chat.Id;

        state.Workspace = chat.Workspace;

        drafts.RestoreDraft();

        state.Refresh();

        if (!state.Runs.ContainsKey(chat.Id))
        {
            _ = connections.CheckSelectionAsync();
        }
    }

    internal async Task NewAsync()
    {
        if (state.FindProject(state.Workspace) == null)
        {
            await NewProjectAsync();

            return;
        }

        drafts.StoreDraft();

        connections.ReadSettings();

        var options = connections.Defaults();

        var chat = ChatConversation.Create("New chat", state.Workspace, options.Model) with
        {
            Options = options
        };

        state.Library.Put(chat);

        await state.Library.SaveAsync(chat.Id);

        SwitchTo(chat.Id);
    }

    internal async Task NewProjectAsync()
    {
        if (!await LoadProjectsAsync())
        {
            return;
        }

        var folder = await dialogs.ProjectFolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var project = projects.Add(folder);

        state.Projects = projects.Load();

        var existing = state.Library.All.FirstOrDefault(c => WorkspaceProject.SameFolder(c.Workspace, project.Folder));

        if (existing != null)
        {
            drafts.StoreDraft();

            SwitchTo(existing.Id);

            return;
        }

        drafts.StoreDraft();

        state.Workspace = project.Folder;

        state.Selected = null;

        await NewAsync();
    }

    internal void SwitchTo(string id)
    {
        drafts.StoreDraft();

        drafts.MarkUiChanged();

        state.Selected = id;

        state.Workspace = state.Library.Get(id).Workspace;

        state.RefreshList();

        drafts.RestoreDraft();

        state.Refresh();

        if (!state.Runs.ContainsKey(id))
        {
            _ = connections.CheckSelectionAsync();
        }
    }

    internal IReadOnlyList<ProjectNavItem> Items(string query)
    {
        var items = new List<ProjectNavItem>();

        foreach (var project in state.Projects)
        {
            var chats = state.Library.All.Where(c => WorkspaceProject.SameFolder(c.Workspace, project.Folder)).ToArray();

            bool matches = project.Folder.Contains(query, StringComparison.OrdinalIgnoreCase);

            var visible = chats.Where(c => matches || c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

            if (!matches && visible.Length == 0)
            {
                continue;
            }

            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project.Folder));

            items.Add(new(project.Folder, null, "▱  " + name, project.Folder));

            foreach (var chat in visible)
            {
                items.Add(new(project.Folder, chat.Id, chat.Title, ConversationLabels.ModelName(chat, state.Providers)));
            }
        }

        return items;
    }
}
