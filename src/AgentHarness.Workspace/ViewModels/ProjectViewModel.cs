using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ProjectViewModel(WorkspaceViewModel state, IProjectStore projects, IWorkspaceDialogs dialogs, IChatRuntime runtime)
{
    internal const string Busy = "Permissions are locked while a chat is running.";

    internal bool CanChange => state.Runs.Count == 0;

    private bool Blocked()
    {
        if (CanChange)
        {
            return false;
        }

        state.Report(Busy);

        return true;
    }

    internal async Task<ToolPickerViewModel?> OpenToolPickerAsync()
    {
        var project = state.CurrentProject;

        if (project == null || Blocked())
        {
            return null;
        }

        var tools = await runtime.AvailableToolsAsync(project.Folder, new ChatModelOptions
        {
            Access = project.Access,
            CommandsEnabled = project.CommandsEnabled,
            ReviewFiles = project.ReviewFiles
        });

        if (project != state.CurrentProject || Blocked())
        {
            return null;
        }

        var picker = new ToolPickerViewModel(tools, project.EnabledTools, names => SaveTools(project, names),
            project.Access, project.CommandsEnabled);

        return picker;
    }

    internal async Task SetAccessAsync(Profile access, bool commands = true)
    {
        var project = state.CurrentProject;

        if (project == null || Blocked())
        {
            return;
        }

        if (access == Profile.FullAccess && !await dialogs.ConfirmAsync("Enable trusted host access?",
            "Commands and code can access files and services outside this folder using your Windows permissions.",
            "Enable trusted access"))
        {
            return;
        }

        if (project != state.CurrentProject || Blocked())
        {
            return;
        }

        bool commandsEnabled = access == Profile.FullAccess;

        if (access == Profile.Project)
        {
            commandsEnabled = commands;
        }

        Update(project, project with
        {
            Access = access,
            CommandsEnabled = commandsEnabled
        });
    }

    internal void SetReviewFiles(bool review)
    {
        var project = state.CurrentProject;

        if (project == null || Blocked())
        {
            return;
        }

        Update(project, project with
        {
            ReviewFiles = review
        });
    }

    private void Update(WorkspaceProject expected, WorkspaceProject updated)
    {
        try
        {
            projects.Update(expected, updated);
        }
        finally
        {
            state.Projects = projects.Load();

            state.RefreshList();

            state.Refresh();
        }
    }

    private void SaveTools(WorkspaceProject original, string[] names)
    {
        var project = state.CurrentProject;

        if (project == null || Blocked() || !WorkspaceProject.SameFolder(project.Folder, original.Folder))
        {
            throw new InvalidOperationException("Reopen the tool picker for the active project.");
        }

        Update(project, project with
        {
            EnabledTools = names
        });
    }
}
