using AgentHarness.Chat.Models;
using AgentHarness.Desktop.Services;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Views;

internal sealed class ProjectActions(WorkspaceViewModel state, NavigationViewModel navigation,
    DesktopDialogs dialogs, ConversationViewModel conversations)
{
    internal Task SelectAsync(ProjectNavItem item)
    {
        navigation.Select(item);

        return Task.CompletedTask;
    }

    internal async Task OpenAsync(ProjectNavItem item)
    {
        var project = Find(item);

        if (project.Archived)
        {
            navigation.ProjectLibrary.Change(project, project with
            {
                Archived = false
            });

            return;
        }

        await navigation.NewInAsync(project.Folder);

        state.FocusComposer();
    }

    internal void Show(Button anchor, ProjectNavItem item, Action<Func<Task>> run)
    {
        if (!item.IsProject)
        {
            run(() => conversations.DeleteNavigationAsync(item));

            return;
        }

        ShowProjectMenu(anchor, item, run);
    }

    private void ShowProjectMenu(Button anchor, ProjectNavItem item, Action<Func<Task>> run)
    {
        var project = Find(item);

        var menu = new MenuFlyout();

        var rename = new MenuFlyoutItem { Text = "Rename project" };

        rename.Click += (_, _) => run(() => RenameAsync(project));

        menu.Items.Add(rename);

        var pin = new MenuFlyoutItem { Text = project.Pinned ? "Unpin" : "Pin to top" };

        pin.Click += (_, _) => run(() => ChangeAsync(project, project with
        {
            Pinned = !project.Pinned
        }));

        menu.Items.Add(pin);

        var archive = new MenuFlyoutItem { Text = "Archive project" };

        archive.Click += (_, _) => run(() => ChangeAsync(project, project with
        {
            Archived = true
        }));

        menu.Items.Add(archive);

        menu.Items.Add(new MenuFlyoutSeparator());

        var delete = new MenuFlyoutItem { Text = "Delete project…" };

        delete.Click += (_, _) => run(() => conversations.DeleteNavigationAsync(item));

        menu.Items.Add(delete);

        menu.ShowAt(anchor);
    }

    private WorkspaceProject Find(ProjectNavItem item)
    {
        var project = state.Projects.First(p => WorkspaceProject.SameFolder(p.Folder, item.Workspace));

        return project;
    }

    private Task ChangeAsync(WorkspaceProject project, WorkspaceProject updated)
    {
        navigation.ProjectLibrary.Change(project, updated);

        return Task.CompletedTask;
    }

    private async Task RenameAsync(WorkspaceProject project)
    {
        var name = await dialogs.RenameItemAsync(ProjectLibraryViewModel.Name(project), "Rename project");

        if (name != null)
        {
            navigation.ProjectLibrary.Change(project, project with
            {
                DisplayName = name
            });
        }
    }
}
