using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class SettingsViewModel(ChatModelOptions options, IConnectionSettings settings, bool manage)
{
    private CancellationTokenSource? _pending;

    private (string Tag, string Endpoint)? _confirm;

    private string[] _models = [];

    private string _key = "";

    private ConnectionProfile _draft = new();

    internal ChatModelOptions Options => options;

    internal bool Manage => manage;

    internal ConnectionProfile[] Presets => settings.Presets;

    internal ConnectionProfile[] Profiles => settings.Profiles;

    internal ConnectionProfile Default => settings.Default;

    internal ConnectionProfile Profile { get; private set; } = new();

    internal bool MakeDefault { get; private set; } = false;

    internal string? Editing { get; private set; } = null;

    internal event Action<string>? StatusChanged;

    internal event Action<string>? DownloadLabelChanged;

    internal event Action<string[], string?>? ModelsChanged;

    internal string EnsureFile()
    {
        var path = settings.EnsureFile();

        return path;
    }

    internal void Reload()
    {
        settings.Load();
    }

    internal void Select(ConnectionProfile profile)
    {
        if (options.Connection == profile.Name)
        {
            profile = profile with
            {
                Window = options.Window,
                TokenBudget = options.TokenBudget,
                CommandMinutes = options.CommandMinutes,
                RunMinutes = options.RunMinutes,
                Think = options.Think
            };
        }

        Profile = profile;

        _draft = profile;

        _key = "";

        Invalidate();
    }

    internal void Update(ConnectionProfile input, string key, bool makeDefault, int index)
    {
        var draft = Profile.AtAddress(input.Endpoint, input.EnvironmentKey ?? "", key.Length > 0) with
        {
            Name = input.Name,
            Model = input.Model,
            Window = input.Window,
            Think = input.Think,
            CommandMinutes = input.CommandMinutes,
            RunMinutes = input.RunMinutes,
            TokenBudget = input.TokenBudget
        };

        bool changed = draft.Endpoint != _draft.Endpoint || draft.EnvironmentKey != _draft.EnvironmentKey;

        if (changed || key != _key)
        {
            Invalidate();
        }

        _draft = draft;

        _key = key;

        MakeDefault = makeDefault;

        var profiles = Profiles;

        bool existing = index >= 0 && index < profiles.Length;

        Editing = null;

        if (existing)
        {
            Editing = profiles[index].Name;
        }
    }

    internal void ResetDownload()
    {
        _confirm = null;

        DownloadLabelChanged?.Invoke("Download model");
    }

    internal void Invalidate()
    {
        ResetDownload();

        _pending?.Cancel();

        _pending = null;

        _models = [];
    }

    internal async Task RefreshAsync()
    {
        Invalidate();

        using var operation = new CancellationTokenSource();

        _pending = operation;

        StatusChanged?.Invoke("Checking connection…");

        try
        {
            var profile = _draft;

            var names = await settings.DiscoverAsync(profile, _key, operation.Token);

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
                StatusChanged?.Invoke(settings.Describe(error, Profile.Name));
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

    private void PopulateModels(string[] names, ConnectionProfile profile)
    {
        _models = names;

        string? selected;

        string preferred = Profile.Model;

        if (!manage && options.Connection == profile.Name)
        {
            preferred = options.Model;
        }

        var saved = profile with
        {
            Model = preferred
        };

        bool currentHistory = options.Connection == profile.Name && options.Model.Length > 0;

        if (currentHistory && names.Contains(options.Model))
        {
            selected = options.Model;
        }
        else
        {
            selected = saved.SelectModel(names);
        }

        StatusChanged?.Invoke($"Connected. Choose from {names.Length} models.");

        if (names.Length == 1)
        {
            StatusChanged?.Invoke("Connected. One model available.");
        }

        if (names.Length == 0)
        {
            StatusChanged?.Invoke("Connected. No chat models available.");
        }
        else if (preferred.Length > 0 && selected == null)
        {
            StatusChanged?.Invoke(preferred + " is unavailable. Choose another model.");
        }

        ModelsChanged?.Invoke(names, selected);
    }

    internal async Task DownloadAsync(string tag)
    {
        if (_pending != null)
        {
            _pending.Cancel();

            return;
        }

        var profile = _draft;

        if (!CanDownload(profile.Endpoint))
        {
            StatusChanged?.Invoke("Choose a local Ollama connection to download models.");

            return;
        }

        if (_confirm != (tag, profile.Endpoint))
        {
            StatusChanged?.Invoke($"Download {tag} to {profile.Endpoint}?");

            DownloadLabelChanged?.Invoke("Confirm download");

            _confirm = (tag, profile.Endpoint);

            return;
        }

        _confirm = null;

        await PullAsync(profile, tag);
    }

    internal bool CanDownload(string address)
    {
        bool local = Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IsLoopback;

        bool supported = local && Profile.Provider == "ollama";

        return supported;
    }

    private async Task PullAsync(ConnectionProfile profile, string tag)
    {
        using var source = new CancellationTokenSource();

        _pending = source;

        DownloadLabelChanged?.Invoke("Cancel download");

        var progress = new Progress<string>(value =>
        {
            if (_pending == source)
            {
                StatusChanged?.Invoke(value);
            }

        });

        try
        {
            await settings.DownloadAsync(profile, tag, progress, source.Token);

            if (!source.IsCancellationRequested)
            {
                await RefreshAsync();
            }
        }
        catch (OperationCanceledException)
        {
            if (_pending == source)
            {
                StatusChanged?.Invoke("Download cancelled. Retry to resume.");
            }
        }
        catch (Exception error)
        {
            if (_pending == source)
            {
                StatusChanged?.Invoke(settings.Describe(error, profile.Name));
            }
        }
        finally
        {
            if (_pending == source)
            {
                _pending = null;

                ResetDownload();
            }
        }
    }

    internal ChatModelOptions Value
    {
        get; private set;

    } = new();

    private ConnectionProfile? _pendingSave;

    internal bool ChangesAccount => _key.Length > 0 || _draft.EnvironmentKey != Profile.EnvironmentKey;

    internal void Persist()
    {
        if (_pendingSave != null)
        {
            settings.Save(_pendingSave, _key, MakeDefault);
        }
    }

    internal void Commit()
    {
        var profile = _draft;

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

        if (!manage && !MakeDefault)
        {
            Value = value;

            return;
        }

        settings.ValidateName(profile.Name, Editing);

        _pendingSave = profile;

        Value = value;
    }

}
