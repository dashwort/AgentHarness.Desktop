using AgentHarness.Desktop.Views;
using AgentHarness.Workspace.WorkspaceState;
using AgentHarness.Domain;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Services;
using AgentHarness.Desktop.WorkspaceState;
using Microsoft.UI.Input;
using Microsoft.UI.System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.System;
using Windows.UI.Core;

namespace AgentHarness.Desktop;

/// <summary>Hosts the native chat workspace.</summary>
public sealed partial class MainWindow : Window
{
    private readonly WorkspaceComposition? _workspace;
    private readonly PaneLayout? _panes;

    /// <summary>Initializes the chat window.</summary>
    public MainWindow()
    {
        StartupLog.Mark("MainWindow InitializeComponent start");

        InitializeComponent();

        Ui.ThemeSettings = ThemeSettings.CreateForWindowId(AppWindow.Id);

        Ui.ThemeSettings.Changed += (_, _) => DispatcherQueue.TryEnqueue(RefreshContrast);

        StartupLog.Mark("MainWindow InitializeComponent end");

        ExtendsContentIntoTitleBar = true;

        StartupLog.Mark("Titlebar extension set");

        SetTitleBar(DragRegion);

        StartupLog.Mark("Titlebar set");

        AppWindow.Resize(new SizeInt32(1440, 900));

        Root.RequestedTheme = ElementTheme.Dark;

        _panes = new(this);

        _workspace = new(this);

        _workspace.State.NavigationChanged += _panes.Apply;

        Root.Loaded += (_, _) => Run(_workspace.InitializeAsync);

        Closed += (_, _) => _workspace.StopAll();
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _panes?.Resize(e.NewSize.Width);
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Navigation.NewAsync());
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        _workspace?.Navigation.Filter();
    }

    private void Home_Click(object sender, RoutedEventArgs e)
    {
        _panes?.CloseOverlays();

        SearchBox.Text = "";

        _workspace?.Navigation.ProjectLibrary.Show();
    }

    private void Archive_Click(object sender, RoutedEventArgs e)
    {
        var library = _workspace!.Navigation.ProjectLibrary;

        SearchBox.Text = "";

        library.Show(!library.Archived);
    }

    private void ChatList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ProjectNavItem item)
        {
            OpenItem(item);
        }
    }

    private void OpenChat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProjectNavItem item })
        {
            OpenItem(item);
        }
    }

    private void OpenItem(ProjectNavItem item)
    {
        if (!item.IsProject)
        {
            _panes?.CloseOverlays();
        }

        Run(() => _workspace!.Actions.SelectAsync(item));
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        _panes?.CloseOverlays();

        SearchBox.Text = "";

        Run(() => _workspace!.Navigation.NewProjectAsync());
    }

    private void ProjectChat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProjectNavItem item })
        {
            _panes?.CloseOverlays();

            SearchBox.Text = "";

            Run(() => _workspace!.Actions.OpenAsync(item));
        }
    }

    private void NavAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProjectNavItem item } button)
        {
            _workspace!.Actions.Show(button, item, Run);
        }
    }

    private void UndoDelete_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Conversations.UndoDeleteAsync());
    }

    private void Permissions_Click(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();

        var modes = new[]
        {
            (Profile.Project, "Project · host commands need approval"),
            (Profile.ReadOnly, "Read only"),
            (Profile.FullAccess, "Full access · host permissions")
        };

        foreach (var (mode, label) in modes)
        {
            string prefix = "";

            bool selected = _workspace!.State.CurrentProject?.Access == mode;

            if (mode == Profile.Project)
            {
                selected &= _workspace.State.CurrentProject?.CommandsEnabled == true;
            }

            if (selected)
            {
                prefix = "✓  ";
            }

            var item = new MenuFlyoutItem { Text = prefix + label };

            item.Click += (_, _) => Run(() => _workspace.Projects.SetAccessAsync(mode));

            menu.Items.Add(item);
        }

        var workspace = _workspace;

        if (workspace?.State.CurrentProject is { Access: Profile.Project } project)
        {
            var noCommands = new MenuFlyoutItem { Text = "Project · disable host commands" };

            noCommands.Click += (_, _) => Run(() => workspace.Projects.SetAccessAsync(Profile.Project, false));

            menu.Items.Add(noCommands);

            AddReviewToggle(menu, project.ReviewFiles);
        }

        menu.ShowAt(PermissionButton);
    }

    private void AddReviewToggle(MenuFlyout menu, bool enabled)
    {
        var review = new ToggleMenuFlyoutItem
        {
            Text = "Review file changes",
            IsChecked = enabled
        };

        review.Click += (_, _) => Run(() =>
        {
            _workspace!.Projects.SetReviewFiles(review.IsChecked);

            return Task.CompletedTask;
        });

        menu.Items.Add(review);
    }

    private void Tools_Click(object sender, RoutedEventArgs e)
    {
        Run(async () =>
        {
            var model = await _workspace!.Projects.OpenToolPickerAsync();

            if (model != null)
            {
                var picker = new ToolPicker(model, _workspace.State.Report);

                picker.Show(ToolsButton);
            }
        });
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Messages.SendOrStopAsync());
    }

    private void JumpLatest_Click(object sender, RoutedEventArgs e)
    {
        _workspace?.Transcript.JumpToLatest();
    }

    private void Transcript_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        _workspace?.Transcript.UpdateScrollIndicator();
    }

    private void Attach_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Drafts.AttachAsync());
    }

    private void Model_Click(object sender, RoutedEventArgs e)
    {
        var options = _workspace?.State.SelectedOptions;

        if (options == null || options.Model.Length == 0)
        {
            Run(() => _workspace!.Connections.SettingsAsync(false));

            return;
        }

        var flyout = new Flyout();

        var settings = new ReasoningMenu(options, _workspace!.State.IsRunning, () =>
        {
            flyout.Hide();

            Run(() => _workspace.Connections.SettingsAsync(false));
        }, (effort, progress) => Run(() => _workspace.Connections.UpdateReasoningAsync(effort, progress)));

        flyout.Content = settings;

        flyout.ShowAt((Button)sender);
    }

    private void Connection_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Connections.SettingsAsync(ConnectionAction.Content as string == "Open Settings"));
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Connections.SettingsAsync());
    }

    private void Workspace_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Conversations.FolderAsync());
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Conversations.RenameAsync());
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Conversations.ExportAsync());
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Conversations.DeleteAsync());
    }

    private void Theme_Click(object sender, RoutedEventArgs e)
    {
        if (Ui.HighContrast)
        {
            return;
        }

        Ui.Light = !Ui.Light;

        Root.RequestedTheme = Ui.Light ? ElementTheme.Light : ElementTheme.Dark;

        Inspector.RefreshTheme();

        _workspace?.State.Refresh();
    }

    private void RefreshContrast()
    {
        Inspector.RefreshTheme();

        _workspace?.State.Refresh();
    }

    private void NavToggle_Click(object sender, RoutedEventArgs e)
    {
        _panes?.ToggleNavigation();
    }

    private void InspectorToggle_Click(object sender, RoutedEventArgs e)
    {
        _panes?.ToggleInspector();
    }

    private void PlanToggle_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.Plans.SetPlanVisibleAsync(PlanToggle.IsChecked == true));
    }

    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            _panes?.CloseOverlays();
        }

        if (!IsDown(VirtualKey.Control))
        {
            return;
        }

        if (e.Key == VirtualKey.N)
        {
            e.Handled = true;

            Run(() => _workspace!.Navigation.NewAsync());
        }
        else if (e.Key == VirtualKey.K)
        {
            e.Handled = true;

            _panes?.OpenNavigation();

            SearchBox.Focus(FocusState.Programmatic);
        }
    }

    private void Composer_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter || IsDown(VirtualKey.Shift))
        {
            return;
        }

        e.Handled = true;

        Run(() => _workspace!.Messages.SendOrStopAsync(false));
    }

    private void Composer_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_workspace != null)
        {
            _workspace.State.Composer = Composer.Text;

            _workspace.Drafts.MarkUiChanged();
        }
    }

    private static bool IsDown(VirtualKey key)
    {
        var state = InputKeyboardSource.GetKeyStateForCurrentThread(key);

        bool down = state.HasFlag(CoreVirtualKeyStates.Down);

        return down;
    }

    internal async void Run(Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception error)
        {
            StatusLabel.Text = "Error · " + error.Message;
        }
    }
}
