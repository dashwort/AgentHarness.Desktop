using AgentHarness.Desktop.Controls;
using AgentHarness.StudioAdapters.Updates;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Views;

internal sealed class UpdatePanel
{
    private readonly MainWindow _window;
    private readonly DesktopUpdates _updates;
    private readonly Func<bool> _prepareForUpdate;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(4) };
    private readonly TextBlock _title = Ui.Text("", 16);
    private readonly TextBlock _notes = Ui.Text("", 13);
    private readonly Button _action = new();

    internal UpdatePanel(MainWindow window, DesktopUpdates updates, Func<bool> prepareForUpdate)
    {
        _window = window;

        _updates = updates;

        _prepareForUpdate = prepareForUpdate;

        _timer.Tick += async (_, _) => await updates.CheckAsync(false);

        updates.Changed += Refresh;

        updates.Notify += Show;

        window.UpdateButton.Click += (_, _) => Show();

        window.UpdateCard.Child = Toast();

        _action.Click += async (_, _) => await ActAsync();

        Refresh();
    }

    internal void Start()
    {
        if (_updates.Installed)
        {
            _timer.Start();

            _ = _updates.CheckAsync(false);
        }
    }

    internal void Stop()
    {
        _timer.Stop();

        _updates.Stop();
    }

    private void Show()
    {
        _window.UpdateCard.Visibility = Visibility.Visible;
    }

    private StackPanel Toast()
    {
        var content = new StackPanel { Spacing = 10 };

        content.Children.Add(_title);

        content.Children.Add(new ScrollViewer { Content = _notes, MaxHeight = 170 });

        content.Children.Add(History());

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };

        var later = new Button { Content = "Later" };

        later.Click += (_, _) => _window.UpdateCard.Visibility = Visibility.Collapsed;

        actions.Children.Add(later);

        actions.Children.Add(_action);

        content.Children.Add(actions);

        return content;
    }

    private static HyperlinkButton History()
    {
        var link = new HyperlinkButton
        {
            Content = "Release notes",
            NavigateUri = new Uri("https://github.com/dashwort/AgentHarness.Desktop/releases")
        };

        return link;
    }

    private void Refresh()
    {
        _title.Text = _updates.Status;

        _notes.Text = _updates.Notes;

        bool visible = _updates.Available || _updates.Busy;

        _window.UpdateButton.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        ToolTipService.SetToolTip(_window.UpdateButton, _updates.Status);

        _action.IsEnabled = !_updates.Busy;

        _action.Content = _updates.Available ? "Download" : "Retry";

        if (_updates.Ready)
        {
            _action.Content = "Update and restart";
        }
    }

    private async Task ActAsync()
    {
        if (!_updates.Ready)
        {
            await _updates.CheckAsync(true);

            return;
        }

        _action.IsEnabled = false;

        try
        {
            await _updates.InstallAsync(_prepareForUpdate);

            _window.Close();
        }
        catch (Exception error)
        {
            _title.Text = error.Message;

            _action.IsEnabled = true;
        }
    }

    internal StackPanel Settings()
    {
        var panel = new StackPanel { Spacing = 10 };

        panel.Children.Add(Ui.Text("Updates", 20));

        string current = _updates.Installed ? _updates.Current : "Portable build · Install Studio for background updates.";

        panel.Children.Add(Ui.Text(current, 13, true));

        var channels = new ComboBox { Header = "Update channel", ItemsSource = new[] { "Stable", "Dev" }, SelectedItem = _updates.Channel };

        var automatic = new CheckBox { Content = "Download updates automatically", IsChecked = _updates.Automatic };

        var status = Ui.Text(_updates.Status, 13, true);

        var check = new Button { Content = "Check for updates", IsEnabled = _updates.Installed };

        panel.Children.Add(channels);

        panel.Children.Add(Ui.Text("Stable receives approved releases. Dev follows passing builds on main. You decide when to restart.", 13, true));

        panel.Children.Add(automatic);

        panel.Children.Add(status);

        panel.Children.Add(check);

        panel.Children.Add(History());

        BindSettings(panel, channels, automatic, status, check);

        return panel;
    }

    private void BindSettings(StackPanel panel, ComboBox channels, CheckBox automatic, TextBlock status, Button check)
    {
        void Apply()
        {
            try
            {
                _window.UpdateCard.Visibility = Visibility.Collapsed;

                _updates.Configure((string)channels.SelectedItem, automatic.IsChecked == true);
            }
            catch (Exception error)
            {
                status.Text = error.Message;
            }
        }

        void Render()
        {
            status.Text = _updates.Status;

            check.IsEnabled = _updates.Installed && !_updates.Busy;
        }

        panel.Loaded += (_, _) =>
        {
            _updates.Changed += Render;

            Render();
        };

        panel.Unloaded += (_, _) => _updates.Changed -= Render;

        channels.SelectionChanged += (_, _) => Apply();

        automatic.Click += (_, _) => Apply();

        check.Click += async (_, _) =>
        {
            await _updates.CheckAsync(false);

            if (_updates.Available)
            {
                Show();
            }
        };
    }
}
