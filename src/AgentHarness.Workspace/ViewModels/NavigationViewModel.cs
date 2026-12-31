using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class NavigationViewModel(WorkspaceViewModel state, IProjectStore projects, IWorkspaceDialogs dialogs,
    DraftViewModel drafts, ConnectionViewModel connections)
{
    internal ProjectLibraryViewModel ProjectLibrary { get; } = new(state, projects, drafts);

    internal async Task InitializeAsync(bool afterUpdate = false)
    {
        await state.Library.LoadAsync();

        await LoadProjectsAsync();

        var preferences = await drafts.RestoreUiStateAsync();

        var selected = state.Library.All.FirstOrDefault(chat => chat.Id == preferences?.Selected);

        if (selected != null && state.FindProject(selected.Workspace) != null)
        {
            state.Selected = selected.Id;

            state.Workspace = selected.Workspace;

            drafts.RestoreDraft();

            state.Refresh();
        }
        else
        {
            state.Clear();
        }

        if (afterUpdate && state.Selected != null && projects.Exists(state.Workspace))
        {
            ProjectLibrary.Open(state.Workspace);

            state.RefreshList();

            connections.ReadSettings();

            _ = connections.CheckSelectionAsync();
        }
        else
        {
            ProjectLibrary.Show();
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
            UnauthorizedAccessException or InvalidOperationException => true,
            _ => false
        };

        return invalid;
    }

    internal void Filter()
    {
        if (state.Refreshing)
        {
            return;
        }

        state.RefreshList();
    }

    internal void Select(ProjectNavItem nav)
    {
        if (nav.ChatId == null)
        {
            ProjectLibrary.Toggle(nav.Workspace);

            return;
        }

        SwitchTo(nav.ChatId);
    }

    internal async Task NewAsync()
    {
        if (state.FindProject(state.Workspace) == null)
        {
            await NewProjectAsync();

            return;
        }

        await NewInAsync(state.Workspace);
    }

    internal async Task NewInAsync(string folder)
    {
        if (state.FindProject(folder) == null || !projects.Exists(folder))
        {
            throw new DirectoryNotFoundException("The project folder is unavailable.");
        }

        connections.ReadSettings();

        var options = connections.Defaults();

        var chat = ChatConversation.Create("New chat", folder, options.Model) with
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

        if (project.Archived)
        {
            projects.Update(project, project with
            {
                Archived = false
            });
        }

        state.Projects = projects.Load();

        var existing = state.Library.All.FirstOrDefault(c => WorkspaceProject.SameFolder(c.Workspace, project.Folder));

        if (existing != null)
        {
            drafts.StoreDraft();

            SwitchTo(existing.Id);

            return;
        }

        await NewInAsync(project.Folder);
    }

    internal void SwitchTo(string id, bool checkConnection = true)
    {
        drafts.StoreDraft();

        drafts.MarkUiChanged();

        state.Selected = id;

        state.Workspace = state.Library.Get(id).Workspace;

        ProjectLibrary.Open(state.Workspace);

        state.RefreshList();

        drafts.RestoreDraft();

        state.Refresh();

        if (checkConnection && !state.Runs.ContainsKey(id))
        {
            _ = connections.CheckSelectionAsync();
        }
    }

    internal IReadOnlyList<ProjectNavItem> Items(string query)
    {
        var items = ProjectLibrary.Items(query, false, false);

        return items;
    }
}
