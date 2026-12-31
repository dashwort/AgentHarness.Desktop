using AgentHarness.Domain;
using AgentHarness.Workspace.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Views;

internal sealed class PermissionPicker(MainWindow window, WorkspaceComposition workspace)
{
    internal void Show()
    {
        var menu = new MenuFlyout();

        var modes = new[]
        {
            (Profile.ReadOnly, "Read-only"),
            (Profile.Project, "Project"),
            (Profile.FullAccess, "Full access")
        };

        var project = workspace.State.CurrentProject;

        foreach (var (mode, label) in modes)
        {
            bool selected = project?.Access == mode;

            string prefix = selected ? "✓  " : "";

            var item = new MenuFlyoutItem { Text = prefix + label };

            if (!selected)
            {
                item.Click += (_, _) => window.Run(() => workspace.Projects.SetAccessAsync(mode));
            }

            menu.Items.Add(item);
        }

        if (project?.Access == Profile.Project)
        {
            menu.Items.Add(new MenuFlyoutSeparator());

            string label = project.CommandsEnabled ? "Disable commands" : "Enable commands with approval";

            var commands = new MenuFlyoutItem { Text = label };

            commands.Click += (_, _) => window.Run(() => workspace.Projects.SetAccessAsync(Profile.Project, !project.CommandsEnabled));

            menu.Items.Add(commands);

            AddReviewToggle(menu, project.ReviewFiles);
        }

        if (!workspace.Projects.CanChange)
        {
            foreach (var item in menu.Items)
            {
                item.IsEnabled = false;
            }

            menu.Items.Insert(0, new MenuFlyoutItem { Text = ProjectViewModel.Busy, IsEnabled = false });
        }

        menu.ShowAt(window.PermissionButton);
    }

    private void AddReviewToggle(MenuFlyout menu, bool enabled)
    {
        var review = new ToggleMenuFlyoutItem
        {
            Text = "Review file changes",
            IsChecked = enabled
        };

        review.Click += (_, _) => window.Run(() =>
        {
            workspace.Projects.SetReviewFiles(review.IsChecked);

            return Task.CompletedTask;
        });

        menu.Items.Add(review);
    }
}
