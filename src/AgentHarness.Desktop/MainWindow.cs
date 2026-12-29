using AgentHarness.Adapters.Security;
using AgentHarness.Desktop.Controllers;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Services;
using AgentHarness.Desktop.WorkspaceState;
using AgentHarness.Chat.Models;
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
    private readonly WorkspaceController? _workspace;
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

        Root.Loaded += (_, _) => Run(_workspace.InitializeAsync);

        Closed += (_, _) => _workspace.StopAll();
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _panes?.Resize(e.NewSize.Width);
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.NewAsync());
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        _workspace?.Filter();
    }

    private void ChatList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_workspace != null && ChatList.SelectedItem is ProjectNavItem)
        {
            Run(() => _workspace.SelectAsync(ChatList.SelectedItem));
        }
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.NewProjectAsync());
    }

    private void NavDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ProjectNavItem item })
        {
            Run(() => _workspace!.DeleteNavigationAsync(item));
        }
    }

    private void UndoDelete_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.UndoDeleteAsync());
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

            bool selected = _workspace!.CurrentProject?.Access == mode;

            if (mode == Profile.Project)
            {
                selected &= _workspace.CurrentProject?.CommandsEnabled == true;
            }

            if (selected)
            {
                prefix = "✓  ";
            }

            var item = new MenuFlyoutItem { Text = prefix + label };

            item.Click += (_, _) => Run(() => _workspace.SetAccessAsync(mode));

            menu.Items.Add(item);
        }

        var workspace = _workspace;

        if (workspace?.CurrentProject is { Access: Profile.Project } project)
        {
            var noCommands = new MenuFlyoutItem { Text = "Project · disable host commands" };

            noCommands.Click += (_, _) => Run(() => workspace.SetAccessAsync(Profile.Project, false));

            menu.Items.Add(noCommands);

            var review = new ToggleMenuFlyoutItem
            {
                Text = "Review file changes",
                IsChecked = project.ReviewFiles
            };

            review.Click += (_, _) => workspace.SetReviewFiles(review.IsChecked);

            menu.Items.Add(review);
        }

        menu.ShowAt(PermissionButton);
    }

    private void Tools_Click(object sender, RoutedEventArgs e)
    {
        var picker = new ToolPicker(_workspace!);

        picker.Show(ToolsButton);
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.SendOrStopAsync());
    }

    private void JumpLatest_Click(object sender, RoutedEventArgs e)
    {
        _workspace?.JumpToLatest();
    }

    private void Transcript_ViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        _workspace?.UpdateScrollIndicator();
    }

    private void Attach_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.AttachAsync());
    }

    private void Model_Click(object sender, RoutedEventArgs e)
    {
        var options = _workspace?.SelectedOptions;

        if (options == null || options.Model.Length == 0)
        {
            Run(() => _workspace!.SettingsAsync(false));

            return;
        }

        var flyout = new Flyout();

        var settings = new ReasoningMenu(options, _workspace!.IsRunning, () =>
        {
            flyout.Hide();

            Run(() => _workspace.SettingsAsync(false));
        }, (effort, progress) => Run(() => _workspace.UpdateReasoningAsync(effort, progress)));

        flyout.Content = settings;

        flyout.ShowAt((Button)sender);
    }

    private void Connection_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.SettingsAsync(ConnectionAction.Content as string == "Open Settings"));
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.SettingsAsync());
    }

    private void Workspace_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.FolderAsync());
    }

    private void Rename_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.RenameAsync());
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.ExportAsync());
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        Run(() => _workspace!.DeleteAsync());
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

        _workspace?.Render();
    }

    private void RefreshContrast()
    {
        Inspector.RefreshTheme();

        _workspace?.Render();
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
        Run(() => _workspace!.SetPlanVisibleAsync(PlanToggle.IsChecked == true));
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

            Run(() => _workspace!.NewAsync());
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

        Run(() => _workspace!.SendOrStopAsync(false));
    }

    private void Composer_TextChanged(object sender, TextChangedEventArgs e)
    {
        _workspace?.MarkUiChanged();
    }

    private static bool IsDown(VirtualKey key)
    {
        var state = InputKeyboardSource.GetKeyStateForCurrentThread(key);

        bool down = state.HasFlag(CoreVirtualKeyStates.Down);

        return down;
    }

    private async void Run(Func<Task> operation)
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
