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

    private readonly StackPanel _details = new() { Spacing = 10 };
    private readonly StackPanel _choice = new() { Spacing = 10 };
    private readonly Button _back = new() { Content = "Edit details" };
    private ContentDialog? _dialog;
    private readonly int _page;
    private readonly int _index;
    private bool _dirty;
    private bool _discard;

    private readonly ComboBox _saved = new() { Header = "Connection", HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly TextBox _name = new() { Header = "Connection name" };

    private readonly PasswordBox _key = new() { Header = "API key", PlaceholderText = "Optional for local servers" };

    private readonly TextBox _environment = new() { Header = "API key environment variable (optional)" };

    private readonly ComboBox _model = new() { Header = "Model", HorizontalAlignment = HorizontalAlignment.Stretch, IsTextSearchEnabled = false };

    private readonly CheckBox _default = new() { Content = "Make default for new chats" };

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

    internal SettingsView(SettingsViewModel state, int index = -1, int page = 0)
    {
        _state = state;

        _page = page;

        _index = index;

        Spacing = 10;

        MinWidth = 345;

        state.StatusChanged += message => _status.Text = message;

        state.ModelsChanged += ShowModels;

        BindInputs();

        bool initial = string.IsNullOrEmpty(state.Default.Model);

        _default.IsChecked = initial;

        Layout();

        Populate(state.Options.Connection);

        _dirty = false;
    }

    private void BindInputs()
    {
        _provider.ItemsSource = _state.Presets.Select(p => p.Name).ToArray();

        _provider.SelectionChanged += (_, _) => ChangePreset();

        _saved.SelectionChanged += (_, _) => LoadConnection();

        _endpoint.TextChanged += (_, _) =>
        {
            _key.Password = "";

            if (!_loading && _endpoint.Text != _state.Profile.Endpoint)
            {
                _environment.Text = "";
            }

            Edited();

            if (_endpoint.Text != _state.Profile.Endpoint)
            {
                _key.PlaceholderText = "Enter a key for this address";
            }
        };

        _key.PasswordChanged += (_, _) => Edited();

        _environment.TextChanged += (_, _) => Edited();

        _refresh.Click += async (_, _) => await DiscoverAsync();

        _back.Click += (_, _) => ShowDetails();

        _model.SelectionChanged += (_, _) =>
        {
            if (!_loading && _model.SelectedItem != null)
            {
                _dirty = true;
            }

            UpdateSave();
        };

        _name.TextChanged += (_, _) => _dirty = true;

        _default.Click += (_, _) => _dirty = true;

        _think.Toggled += (_, _) => _dirty = true;

    }

    private void ShowModels(string[] names, string? selected)
    {
        _loading = true;

        _model.ItemsSource = names;

        _model.SelectedItem = selected;

        _loading = false;

        _refresh.Content = "Refresh models";

        if (_state.Manage && names.Length > 0)
        {
            _details.Visibility = Visibility.Collapsed;

            _choice.Visibility = Visibility.Visible;

            _back.Visibility = Visibility.Visible;
        }

        UpdateSave();
    }

    private void Layout()
    {
        if (_state.Manage)
        {
            _details.Children.Add(Ui.Text("1 of 2 · Test your provider before choosing a model.", 13, true));

            _details.Children.Add(_provider);

            _details.Children.Add(_name);

            _details.Children.Add(_endpoint);

            _details.Children.Add(_key);

            _details.Children.Add(_environment);

            _choice.Children.Add(Ui.Text("2 of 2 · Choose a model and save.", 13, true));

            _choice.Children.Add(_back);

            _choice.Visibility = Visibility.Collapsed;
        }
        else
        {
            _details.Children.Add(_saved);
        }

        _details.Children.Add(_refresh);

        Children.Add(_details);

        Children.Add(_status);

        _choice.Children.Add(_model);

        _choice.Children.Add(_default);

        Children.Add(_choice);

        Children.Add(_error);

        var advanced = new StackPanel { Spacing = 8 };

        foreach (var number in new[] { _window, _budget, _commandMinutes, _runMinutes })
        {
            number.ValueChanged += (_, _) => _dirty = true;

            advanced.Children.Add(number);
        }

        if (_state.Manage)
        {
            _think.Header = "Request reasoning by default for new chats";

            advanced.Children.Add(_think);
        }

        _choice.Children.Add(new Expander { Header = "Run settings", Content = advanced, IsExpanded = _page == 2 });
    }

    private void ShowDetails()
    {
        _choice.Visibility = Visibility.Collapsed;

        _details.Visibility = Visibility.Visible;

        Invalidate();
    }

    private void UpdateSave()
    {
        if (_dialog != null)
        {
            _dialog.IsPrimaryButtonEnabled = _state.CanSave(_model.SelectedItem as string ?? "");
        }
    }

    private void Populate(string? connection)
    {
        _loading = true;

        var profiles = _state.Profiles;

        var current = profiles.FirstOrDefault(p => p.Name == connection) ?? _state.Default;

        var choices = profiles.Select(p => p.Name).ToList();

        _saved.ItemsSource = choices;

        _saved.SelectedItem = current.Name;

        if (_state.Manage && _index < 0)
        {
            _loading = false;

            _default.IsChecked = false;

            _provider.SelectedItem = _state.Presets.First(p => p.Provider == "compatible").Name;

            return;
        }

        if (_state.Manage)
        {
            _saved.SelectedIndex = _index;

            _name.IsReadOnly = true;

            _provider.IsEnabled = false;

            _default.IsChecked = profiles[_index].Name == _state.Default.Name;

            _default.IsEnabled = _default.IsChecked != true;
        }

        _loading = false;

        LoadConnection();
    }

    private void LoadConnection()
    {
        if (_loading || _saved.SelectedIndex < 0)
        {
            return;
        }

        var profile = _state.Profiles[_saved.SelectedIndex];

        _loading = true;

        _provider.SelectedItem = _state.Presets.Single(p => p.Provider == profile.Provider).Name;

        _loading = false;

        Fill(profile);

        if (!_state.Manage || _page != 0)
        {
            _ = DiscoverAsync();
        }
    }

    private void ChangePreset()
    {
        if (_loading || _provider.SelectedIndex < 0)
        {
            return;
        }

        var template = _state.Presets[_provider.SelectedIndex];

        Fill(template);

        _name.Text = _state.SuggestName(template.Name);

        _dirty = true;
    }

    private void Fill(ConnectionProfile profile)
    {
        _loading = true;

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

        _loading = false;

        bool hasKey = profile.Credential != null;

        _key.PlaceholderText = hasKey ? "Key saved · enter a replacement" : "Enter a key or use the variable below";

        Invalidate();
    }

    private void Edited()
    {
        _dirty = true;

        Invalidate();
    }

    private void Invalidate()
    {
        _state.Invalidate();

        _model.ItemsSource = null;

        UpdateSave();

        _refresh.Content = "Test connection";

        _error.Text = "";

        _status.Text = "Test the connection to list models.";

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

        int index = _state.Manage ? _index : _saved.SelectedIndex;

        _state.Update(input, _key.Password, _default.IsChecked == true, index);
    }

    private async Task DiscoverAsync()
    {
        try
        {
            Capture();

            _state.ValidateDraft();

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
        _dialog = dialog;

        UpdateSave();

        dialog.CloseButtonClick += (_, args) =>
        {
            if (_state.Manage && _dirty && !_discard)
            {
                args.Cancel = true;

                _discard = true;

                dialog.CloseButtonText = "Discard changes";

                _error.Text = "Changes have not been saved. Choose Discard changes to leave.";
            }
        };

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
