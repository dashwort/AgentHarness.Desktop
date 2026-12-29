using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Chat.Models;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.WorkspaceState;

internal sealed class ModelSettings : StackPanel
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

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

    private readonly ProviderSettings _store;

    private readonly ChatModelOptions _options;

    private readonly bool _manage;

    private ProviderProfile _profile = new();

    private CancellationTokenSource? _pending;

    private (string, string)? _confirm;

    private bool _loading;

    private string[] _models = [];

    private readonly ComboBox _provider = new() { Header = DesktopText.Get("Provider"), HorizontalAlignment = HorizontalAlignment.Stretch };

    private readonly TextBox _endpoint = new() { Header = DesktopText.Get("Endpoint") };

    private readonly NumberBox _window = new() { Header = DesktopText.Get("ContextWindow"), Minimum = 1024, Maximum = 2000000 };

    private readonly NumberBox _commandMinutes = new() { Header = DesktopText.Get("CommandMinutes"), Minimum = 1, Maximum = 1440 };

    private readonly NumberBox _runMinutes = new() { Header = DesktopText.Get("RunMinutes"), Minimum = 1, Maximum = 1440 };

    private readonly NumberBox _budget = new() { Header = DesktopText.Get("RunTokenBudget"), Minimum = 1024, Maximum = 40000000 };

    private readonly ToggleSwitch _think = new() { Header = DesktopText.Get("RequestModelReasoning"), OnContent = DesktopText.Get("On"), OffContent = DesktopText.Get("Off") };
    private readonly TextBlock _error = Ui.Text("", 12, true);

    internal ModelSettings(ChatModelOptions options, ProviderSettings store, bool manage)
    {
        Spacing = 10;

        MinWidth = 345;

        _store = store;

        _options = options;

        _manage = manage;

        _provider.ItemsSource = ProviderCatalog.Presets.Select(p => p.Name).ToArray();

        _provider.SelectionChanged += (_, _) => ChangePreset();

        _saved.SelectionChanged += (_, _) => LoadConnection();

        _endpoint.TextChanged += (_, _) =>
        {
            _key.Password = "";

            Invalidate();

            if (_endpoint.Text != _profile.Endpoint)
            {
                _key.PlaceholderText = "Enter a key for this address";
            }
        };

        _key.PasswordChanged += (_, _) => Invalidate();

        _environment.TextChanged += (_, _) => Invalidate();

        _tag.TextChanged += (_, _) => ResetDownload();

        _refresh.Click += async (_, _) => await RefreshAsync();

        _pull.Click += async (_, _) => await DownloadAsync();

        _window.Value = options.Window;

        _budget.Value = options.TokenBudget;

        _commandMinutes.Value = options.CommandMinutes;

        _runMinutes.Value = options.RunMinutes;

        _think.IsOn = options.Think;

        bool initial = string.IsNullOrEmpty(store.Current.Default.Model);

        bool currentDefault = manage && options.Connection == store.Current.DefaultProvider;

        _default.IsChecked = initial || currentDefault;

        Layout();

        Populate(options.Connection);
    }

    private void ResetDownload()
    {
        _confirm = null;

        _pull.Content = "Download model";
    }

    private void Layout()
    {
        if (_manage)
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

        if (_manage)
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

        if (_manage)
        {
            _think.Header = "Request reasoning by default for new chats";

            advanced.Children.Add(_think);
        }

        Children.Add(new Expander { Header = "Run settings", Content = advanced });

        if (_manage)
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
            if (!File.Exists(_store.FilePath))
            {
                _store.Save(_store.Current.Default);
            }

            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(_store.FilePath);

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
            _store.Load();

            _error.Text = "";

            Populate(_store.Current.DefaultProvider);
        }
        catch (Exception error)
        {
            _error.Text = "Check appsettings.json. " + error.Message;
        }
    }

    private void Populate(string? connection)
    {
        _loading = true;

        var profiles = _store.Current.Providers;

        var current = profiles.FirstOrDefault(p => p.Name == connection) ?? _store.Current.Default;

        var choices = profiles.Select(p => p.Name).ToList();

        if (_manage)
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

        if (_saved.SelectedIndex == _store.Current.Providers.Length)
        {
            _provider.SelectedIndex = -1;

            _provider.SelectedIndex = 0;

            _name.Text = "New connection";

            _default.IsChecked = string.IsNullOrEmpty(_store.Current.Default.Model);

            return;
        }

        var profile = _store.Current.Providers[_saved.SelectedIndex];

        _loading = true;

        _provider.SelectedItem = ProviderCatalog.Presets.Single(p => p.Provider == profile.Provider).Name;

        _loading = false;

        Fill(profile);

        _ = RefreshAsync();
    }

    private void ChangePreset()
    {
        if (_loading || _provider.SelectedIndex < 0)
        {
            return;
        }

        var template = ProviderCatalog.Presets[_provider.SelectedIndex];

        Fill(template);

        if (_store.Current.Providers.Any(p => p.Name == template.Name))
        {
            _name.Text += " 2";
        }
    }

    private void Fill(ProviderProfile profile)
    {
        _profile = profile;

        if (_options.Connection != profile.Name)
        {
            _window.Value = profile.Window;

            _budget.Value = profile.TokenBudget;

            _commandMinutes.Value = profile.CommandMinutes;

            _runMinutes.Value = profile.RunMinutes;

            _think.IsOn = profile.Think;
        }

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
        _confirm = null;

        _pull.Content = "Download model";

        _pending?.Cancel();

        _pending = null;

        _models = [];

        _model.ItemsSource = null;

        _refresh.Content = "Test connection";

        _error.Text = "";

        _status.Text = "Test the connection to list models.";

        bool local = Uri.TryCreate(_endpoint.Text, UriKind.Absolute, out var uri) && uri.IsLoopback;

        bool install = local && _profile.Provider == "ollama";

        var visible = install ? Visibility.Visible : Visibility.Collapsed;

        _tag.Visibility = visible;

        _pull.Visibility = visible;

        _library.Visibility = visible;
    }

    private ProviderProfile Draft()
    {
        string endpoint = _endpoint.Text.Trim().TrimEnd('/');

        string? environment = _environment.Text.Trim();

        bool replaced = _key.Password.Length > 0 || environment != (_profile.EnvironmentKey ?? "");

        string? credential = _profile.Credential;

        if (replaced || endpoint != _profile.Endpoint)
        {
            credential = null;
        }

        if (endpoint != _profile.Endpoint && environment == _profile.EnvironmentKey && environment.Length > 0)
        {
            throw new ArgumentException("Clear the old environment variable before changing the address.");
        }

        if (environment.Length == 0 || _key.Password.Length > 0)
        {
            environment = null;
        }

        var value = _profile with
        {
            Name = _name.Text.Trim(),
            Endpoint = endpoint,
            Credential = credential,
            EnvironmentKey = environment,
            KeyEndpoint = endpoint,
            Model = _model.SelectedItem as string ?? "",
            Window = (int)_window.Value,
            Think = _think.IsOn,
            CommandMinutes = (int)_commandMinutes.Value,
            RunMinutes = (int)_runMinutes.Value,
            TokenBudget = (int)_budget.Value
        };

        return value;
    }

    private string? Resolve(ProviderProfile profile)
    {
        if (_key.Password.Length > 0)
        {
            var value = _key.Password;

            return value;
        }

        var key = profile.ReadKey();

        return key;
    }

    private async Task RefreshAsync()
    {
        Invalidate();

        using var operation = new CancellationTokenSource();

        _pending = operation;

        _status.Text = "Checking connection…";

        try
        {
            var profile = Draft();

            var names = await ModelDiscovery.ListAsync(Client, profile, Resolve(profile), operation.Token);

            if (operation.IsCancellationRequested)
            {
                return;
            }

            PopulateModels(names, profile);
        }
        catch (Exception error)
        {
            if (!operation.IsCancellationRequested)
            {
                _status.Text = ProviderNotice.Describe(error, _profile.Name);
            }
        }
        finally
        {
            if (_pending == operation)
            {
                _pending = null;
            }
        }
    }

    private void PopulateModels(string[] names, ProviderProfile profile)
    {
        _models = names;

        _model.ItemsSource = names;

        string preferred = _profile.Model;

        if (!_manage && _options.Connection == profile.Name)
        {
            preferred = _options.Model;
        }

        var saved = profile with
        {
            Model = preferred
        };

        bool currentHistory = _options.Connection == profile.Name && _options.Model.Length > 0;

        if (currentHistory && names.Contains(_options.Model))
        {
            _model.SelectedItem = _options.Model;
        }
        else
        {
            _model.SelectedItem = saved.SelectModel(names);
        }

        _status.Text = $"Connected. Choose from {names.Length} models.";

        if (names.Length == 1)
        {
            _status.Text = "Connected. One model available.";
        }

        if (names.Length == 0)
        {
            _status.Text = "Connected. No chat models available.";
        }
        else if (preferred.Length > 0 && _model.SelectedItem == null)
        {
            _status.Text = preferred + " is unavailable. Choose another model.";
        }

        _refresh.Content = "Refresh models";
    }

    private async Task DownloadAsync()
    {
        if (_pending != null)
        {
            _pending.Cancel();

            return;
        }

        try
        {
            var profile = Draft();

            var tag = _tag.Text.Trim();

            _status.Text = $"Download {tag} to {profile.Endpoint}?";

            _pull.Content = "Confirm download";

            if (_confirm != (tag, profile.Endpoint))
            {
                _confirm = (tag, profile.Endpoint);

                return;
            }

            _confirm = null;

            await PullAsync(profile, tag);
        }
        catch (Exception error)
        {
            _status.Text = error.Message;
        }
    }

    private async Task PullAsync(ProviderProfile profile, string tag)
    {
        using var source = new CancellationTokenSource();

        _pending = source;

        _pull.Content = "Cancel download";

        var progress = new Progress<string>(value =>
        {
            if (_pending == source)
            {
                _status.Text = value;
            }

        });

        try
        {
            await OllamaDownload.PullAsync(Client, profile, tag, progress, source.Token);

            if (!source.IsCancellationRequested)
            {
                await RefreshAsync();
            }
        }
        catch (OperationCanceledException)
        {
            _status.Text = "Download cancelled. Retry to resume.";
        }
        finally
        {
            if (_pending == source)
            {
                _pending = null;
            }

            _pull.Content = "Download model";
        }
    }

    internal ChatModelOptions Value
    {
        get; private set;

    } = new();

    internal void BindValidation(ContentDialog dialog)
    {
        dialog.Closed += (_, _) => _pending?.Cancel();

        dialog.PrimaryButtonClick += (_, args) =>
        {
            try
            {
                Commit();
            }
            catch (Exception error)
            {
                _error.Text = error.Message;

                _error.StartBringIntoView();

                args.Cancel = true;
            }
        };
    }

    private ProviderProfile? _pendingSave;

    internal bool ChangesAccount => _key.Password.Length > 0 || _environment.Text.Trim() != (_profile.EnvironmentKey ?? "");

    internal void Persist()
    {
        if (_pendingSave != null)
        {
            Save(_pendingSave);
        }
    }

    private void Commit()
    {
        var profile = Draft();

        if (!_models.Contains(profile.Model))
        {
            throw new ArgumentException("Test the connection and choose an available model.");
        }

        var value = new ChatModelOptions(profile.Provider, profile.Model, profile.Endpoint,
            profile.Window, profile.Think, profile.TokenBudget)
        {
            CommandMinutes = profile.CommandMinutes,
            RunMinutes = profile.RunMinutes,
            Connection = profile.Name
        };

        value.Validate();

        if (!_manage && _default.IsChecked != true)
        {
            Value = value;

            return;
        }

        string? editing = null;

        if (_saved.SelectedIndex >= 0 && _saved.SelectedIndex < _store.Current.Providers.Length)
        {
            editing = _store.Current.Providers[_saved.SelectedIndex].Name;
        }

        _store.Current.ValidateName(profile.Name, editing);

        _pendingSave = profile;

        Value = value;
    }

    private void Save(ProviderProfile profile)
    {
        string? id = null;

        if (_key.Password.Length > 0)
        {
            id = ProviderCredentials.Store(profile.Address(), _key.Password);

            profile = profile with
            {
                Credential = id
            };
        }

        try
        {
            _store.Save(profile, _default.IsChecked == true);
        }
        catch
        {
            if (id != null)
            {
                ProviderCredentials.Remove(id, profile.Address());
            }

            throw;
        }
    }
}
