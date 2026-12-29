using AgentHarness.Workspace.Models;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Views;

internal sealed class SettingsView : StackPanel
{
    private readonly SettingsViewModel _state;

    private bool _loading;

    private readonly ComboBox _saved = new() { Header = "Connection", HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly TextBox _name = new() { Header = "Connection name" };

    private readonly PasswordBox _key = new() { Header = "API key", PlaceholderText = "Optional for local servers" };

    private readonly TextBox _environment = new() { Header = "API key environment variable (optional)" };

    private readonly ComboBox _model = new() { Header = "Model", HorizontalAlignment = HorizontalAlignment.Stretch, IsTextSearchEnabled = true };

    private readonly TextBox _tag = new() { Header = "Ollama model tag", PlaceholderText = "Enter a tag from the Ollama library" };

    private readonly CheckBox _default = new() { Content = "Make default for new chats" };

    private readonly Button _pull = new() { Content = "Download model" };

    private readonly Button _refresh = new() { Content = "Test connection" };

    private readonly TextBlock _status = Ui.Text("", 13, true);

    private readonly ComboBox _provider = new() { Header = DesktopText.Get("Provider"), HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly TextBox _endpoint = new() { Header = DesktopText.Get("Endpoint") };

    private readonly NumberBox _window = new() { Header = DesktopText.Get("ContextWindow"), Minimum = 1024, Maximum = 2000000 };

    private readonly NumberBox _commandMinutes = new() { Header = DesktopText.Get("CommandMinutes"), Minimum = 1, Maximum = 1440 };

    private readonly NumberBox _runMinutes = new() { Header = DesktopText.Get("RunMinutes"), Minimum = 1, Maximum = 1440 };

    private readonly NumberBox _budget = new() { Header = DesktopText.Get("RunTokenBudget"), Minimum = 1024, Maximum = 40000000 };

    private readonly ToggleSwitch _think = new() { Header = DesktopText.Get("RequestModelReasoning"), OnContent = DesktopText.Get("On"), OffContent = DesktopText.Get("Off") };
    private readonly TextBlock _error = Ui.Text("", 12, true);

    internal SettingsView(SettingsViewModel state)
    {
        _state = state;

        Spacing = 10;

        MinWidth = 345;

        var options = state.Options;

        state.StatusChanged += message => _status.Text = message;

        state.DownloadLabelChanged += text => _pull.Content = text;

        state.ModelsChanged += ShowModels;

        BindInputs();

        bool initial = string.IsNullOrEmpty(state.Default.Model);

        bool currentDefault = state.Manage && options.Connection == state.Default.Name;

        _default.IsChecked = initial || currentDefault;

        Layout();

        Populate(options.Connection);
    }

    private void BindInputs()
    {
        _provider.ItemsSource = _state.Presets.Select(p => p.Name).ToArray();

        _provider.SelectionChanged += (_, _) => ChangePreset();

        _saved.SelectionChanged += (_, _) => LoadConnection();

        _endpoint.TextChanged += (_, _) =>
        {
            _key.Password = "";

            Invalidate();

            if (_endpoint.Text != _state.Profile.Endpoint)
            {
                _key.PlaceholderText = "Enter a key for this address";
            }
        };

        _key.PasswordChanged += (_, _) => Invalidate();

        _environment.TextChanged += (_, _) => Invalidate();

        _tag.TextChanged += (_, _) => _state.ResetDownload();

        _refresh.Click += async (_, _) => await DiscoverAsync();

        _pull.Click += async (_, _) => await DiscoverAsync(true);
    }

    private void ShowModels(string[] names, string? selected)
    {
        _model.ItemsSource = names;

        _model.SelectedItem = selected;

        _refresh.Content = "Refresh models";
    }

    private void Layout()
    {
        if (_state.Manage)
        {
            var open = new Button { Content = "Open settings file" };

            open.Click += (_, _) => OpenFile();

            Children.Add(open);
        }

        Children.Add(_saved);

        Children.Add(_error);

        Children.Add(_refresh);

        Children.Add(_status);

        Children.Add(_model);

        if (_state.Manage)
        {
            Children.Add(_provider);

            Children.Add(_name);

            Children.Add(_endpoint);

            Children.Add(_key);

            Children.Add(_environment);
        }

        Children.Add(_default);

        Children.Add(_tag);

        Children.Add(_pull);

        Children.Add(_library);

        var advanced = new StackPanel { Spacing = 8 };

        advanced.Children.Add(_window);

        advanced.Children.Add(_budget);

        advanced.Children.Add(_commandMinutes);

        advanced.Children.Add(_runMinutes);

        if (_state.Manage)
        {
            _think.Header = "Request reasoning by default for new chats";

            advanced.Children.Add(_think);
        }

        Children.Add(new Expander { Header = "Run settings", Content = advanced });

        if (_state.Manage)
        {
            AddFileActions();
        }
    }

    private readonly HyperlinkButton _library = new() { Content = "Browse Ollama library", NavigateUri = new Uri("https://ollama.com/library") };

    private void AddFileActions()
    {
        var reload = new Button { Content = "Reload" };

        reload.Click += (_, _) => Reload();

        Children.Add(reload);
    }

    private async void OpenFile()
    {
        try
        {
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(_state.EnsureFile());

            await Windows.System.Launcher.LaunchFileAsync(file);
        }
        catch (Exception error)
        {
            _error.Text = error.Message;
        }
    }

    private void Reload()
    {
        try
        {
            _state.Reload();

            _error.Text = "";

            Populate(_state.Default.Name);
        }
        catch (Exception error)
        {
            _error.Text = "Check appsettings.json. " + error.Message;
        }
    }

    private void Populate(string? connection)
    {
        _loading = true;

        var profiles = _state.Profiles;

        var current = profiles.FirstOrDefault(p => p.Name == connection) ?? _state.Default;

        var choices = profiles.Select(p => p.Name).ToList();

        if (_state.Manage)
        {
            choices.Add("+ Add provider");
        }

        _saved.ItemsSource = choices;

        _saved.SelectedItem = current.Name;

        _loading = false;

        LoadConnection();
    }

    private void LoadConnection()
    {
        if (_loading || _saved.SelectedIndex < 0)
        {
            return;
        }

        if (_saved.SelectedIndex == _state.Profiles.Length)
        {
            _provider.SelectedIndex = -1;

            _provider.SelectedIndex = 0;

            _name.Text = "New connection";

            _default.IsChecked = string.IsNullOrEmpty(_state.Default.Model);

            return;
        }

        var profile = _state.Profiles[_saved.SelectedIndex];

        _loading = true;

        _provider.SelectedItem = _state.Presets.Single(p => p.Provider == profile.Provider).Name;

        _loading = false;

        Fill(profile);

        _ = DiscoverAsync();
    }

    private void ChangePreset()
    {
        if (_loading || _provider.SelectedIndex < 0)
        {
            return;
        }

        var template = _state.Presets[_provider.SelectedIndex];

        Fill(template);

        if (_state.Profiles.Any(p => p.Name == template.Name))
        {
            _name.Text += " 2";
        }
    }

    private void Fill(ConnectionProfile profile)
    {
        _state.Select(profile);

        profile = _state.Profile;

        _window.Value = profile.Window;

        _budget.Value = profile.TokenBudget;

        _commandMinutes.Value = profile.CommandMinutes;

        _runMinutes.Value = profile.RunMinutes;

        _think.IsOn = profile.Think;

        _name.Text = profile.Name;

        _endpoint.Text = profile.Endpoint;

        _key.Password = "";

        _environment.Text = profile.EnvironmentKey ?? "";

        bool hasKey = profile.Credential != null;

        _key.PlaceholderText = hasKey ? "Key saved · enter a replacement" : "Enter a key or use the variable below";

        Invalidate();
    }

    private void Invalidate()
    {
        _state.Invalidate();

        _model.ItemsSource = null;

        _refresh.Content = "Test connection";

        _error.Text = "";

        _status.Text = "Test the connection to list models.";

        bool install = _state.CanDownload(_endpoint.Text);

        var visible = install ? Visibility.Visible : Visibility.Collapsed;

        _tag.Visibility = visible;

        _pull.Visibility = visible;

        _library.Visibility = visible;
    }

    private void Capture()
    {
        var input = _state.Profile with
        {
            Name = _name.Text.Trim(),
            Endpoint = _endpoint.Text,
            EnvironmentKey = _environment.Text,
            Model = _model.SelectedItem as string ?? "",
            Window = (int)_window.Value,
            Think = _think.IsOn,
            CommandMinutes = (int)_commandMinutes.Value,
            RunMinutes = (int)_runMinutes.Value,
            TokenBudget = (int)_budget.Value
        };

        _state.Update(input, _key.Password, _default.IsChecked == true, _saved.SelectedIndex);
    }

    private async Task DiscoverAsync(bool download = false)
    {
        try
        {
            Capture();

            if (download)
            {
                await _state.DownloadAsync(_tag.Text.Trim());

                return;
            }

            Invalidate();

            await _state.RefreshAsync();
        }
        catch (Exception error)
        {
            _status.Text = error.Message;
        }
    }

    internal void BindValidation(ContentDialog dialog)
    {
        dialog.Closed += (_, _) => _state.Invalidate();

        dialog.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                Capture();

                _state.Commit();
            }
            catch (Exception error)
            {
                _error.Text = error.Message;

                _error.StartBringIntoView();

                args.Cancel = true;
            }
        };
    }

}
