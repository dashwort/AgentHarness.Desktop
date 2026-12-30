using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ConnectionViewModel(WorkspaceViewModel state, IWorkspaceDialogs dialogs, IProviderDirectory providers)
{
    private CancellationTokenSource? _probe;

    private string? _settingsError;

    private readonly Dictionary<string, (string Message, string Action)> _issues = [];

    internal void Stop()
    {
        _probe?.Cancel();
    }

    internal ChatModelOptions Defaults()
    {
        var options = providers.Defaults();

        return options;
    }

    internal async Task SettingsAsync(bool manage = true)
    {
        if (state.Selected == null)
        {
            await SettingsWithoutChatAsync(manage);

            return;
        }

        await SettingsForChatAsync(state.Selected, manage);
    }

    private async Task SettingsForChatAsync(string id, bool manage)
    {
        if (state.Runs.ContainsKey(id))
        {
            return;
        }

        var chat = state.Library.Get(id);

        _probe?.Cancel();

        ReadSettings();

        var form = await dialogs.SettingsAsync(chat.Options, manage);

        if (form == null || state.Selected != id)
        {
            ReadSettings();

            _ = CheckSelectionAsync();

            return;
        }

        bool sameModel = form.Value.Model == chat.Options.Model && form.Value.Provider == chat.Options.Provider;

        var options = form.Value with
        {
            Progress = chat.Options.Progress,
            Effort = sameModel ? chat.Options.Effort : null
        };

        if (!await ConfirmSwitchAsync(chat, options, form.ChangesAccount))
        {
            _ = CheckSelectionAsync();

            return;
        }

        try
        {
            form.Persist();
        }
        catch (Exception error)
        {
            await dialogs.ErrorAsync(error.Message);

            _ = CheckSelectionAsync();

            return;
        }

        _settingsError = null;

        _probe?.Cancel();

        await ChooseAsync(chat, options);
    }

    private async Task SettingsWithoutChatAsync(bool manage)
    {
        ReadSettings();

        var form = await dialogs.SettingsAsync(providers.Defaults(), manage);

        if (form == null)
        {
            return;
        }

        try
        {
            form.Persist();

            ReadSettings();
        }
        catch (Exception error)
        {
            await dialogs.ErrorAsync(error.Message);
        }
    }

    internal void ReadSettings()
    {
        try
        {
            providers.Load();

            _settingsError = null;
        }
        catch (Exception error)
        {
            _settingsError = "Check appsettings.json. " + error.Message;
        }
    }

    private async Task ChooseAsync(ChatConversation chat, ChatModelOptions options)
    {
        _issues.Remove(chat.Id);

        var current = state.Library.Get(chat.Id);

        if (current.Options == options && current.Model == options.Model)
        {
            if (state.Selected == chat.Id)
            {
                ShowConnection(current);
            }

            return;
        }

        state.Library.Put(current with
        {
            Options = options,
            Model = options.Model
        });

        await state.Library.SaveAsync(chat.Id);

        state.RefreshList();

        state.Refresh();
    }

    private async Task<bool> ConfirmSwitchAsync(ChatConversation chat, ChatModelOptions options, bool accountChanged)
    {
        if (chat.Messages.Length == 0)
        {
            return true;
        }

        if (!chat.Options.RequiresConfirmation(options, accountChanged))
        {
            return true;
        }

        bool accepted = await dialogs.ConfirmAsync("Switch connection?",
            $"Sending another message will share the prior conversation with {options.Connection} at {options.Endpoint}.", "Switch");

        return accepted;
    }

    internal void ShowConnection(ChatConversation chat)
    {
        var message = _settingsError;

        string action = "Open Settings";

        if (message == null && _issues.TryGetValue(chat.Id, out var issue))
        {
            message = issue.Message;

            action = issue.Action;
        }

        state.ShowConnection(message, action);
    }

    internal async Task CheckSelectionAsync()
    {
        _probe?.Cancel();

        if (state.Selected == null)
        {
            return;
        }

        if (_settingsError != null)
        {
            ShowConnection(state.Library.Get(state.Selected));

            return;
        }

        using var probe = new CancellationTokenSource();

        _probe = probe;

        var chat = state.Library.Get(state.Selected);

        try
        {
            await DiscoverAsync(chat, probe.Token);
        }
        catch (Exception error)
        {
            if (!probe.IsCancellationRequested)
            {
                _issues[chat.Id] = (providers.Describe(error, chat.Options.Provider), "Open Settings");

                if (state.Selected == chat.Id)
                {
                    ShowConnection(state.Library.Get(chat.Id));
                }
            }
        }
        finally
        {
            if (_probe == probe)
            {
                _probe = null;
            }
        }
    }

    private async Task DiscoverAsync(ChatConversation chat, CancellationToken token)
    {
        var profile = providers.Match(chat.Options);

        if (profile == null || profile.Endpoint != chat.Options.Endpoint || profile.Provider != chat.Options.Provider)
        {
            _issues[chat.Id] = ("Choose a connection to continue this conversation.", "Open Settings");

            ShowConnection(chat);

            return;
        }

        _issues[chat.Id] = ("Checking " + profile.Name + "…", "Open Settings");

        ShowConnection(chat);

        var models = await providers.DiscoverAsync(profile, token);

        token.ThrowIfCancellationRequested();

        if (state.Selected != chat.Id || state.Runs.ContainsKey(chat.Id))
        {
            return;
        }

        await SelectAvailableAsync(chat, profile, models);
    }

    private async Task SelectAvailableAsync(ChatConversation chat, ProviderChoice profile, string[] models)
    {
        string wanted = chat.Options.Model;

        if (wanted.Length == 0 && chat.Messages.Length == 0)
        {
            wanted = profile.Model;
        }

        var model = providers.SelectModel(profile, wanted, models);

        bool missingChoice = chat.Messages.Length > 0 && wanted.Length == 0;

        if (model == null || missingChoice)
        {
            _issues[chat.Id] = Missing(profile, wanted, models);

            ShowConnection(chat);

            return;
        }

        if (profile.Model.Length == 0 && chat.Messages.Length == 0 && chat.Options.Model.Length == 0)
        {
            providers.SaveSelection(profile, model);
        }

        var current = state.Library.Get(chat.Id).Options;

        await ChooseAsync(chat, current with
        {
            Model = model,
            Effort = model == current.Model ? current.Effort : null,
            Connection = profile.Name
        });
    }

    private static (string, string) Missing(ProviderChoice profile, string saved, string[] names)
    {
        if (names.Length == 0 && profile.Provider == "ollama" && profile.IsLocal)
        {
            var download = ("Ollama has no chat models. Download a model to begin.", "Download model");

            return download;
        }

        if (saved.Length > 0)
        {
            var notice = ($"{saved} is unavailable on {profile.Name}. Choose a replacement.", "Choose another model");

            return notice;
        }

        if (names.Length == 0)
        {
            var notice = ("No chat models found. Check access in Settings.", "Open Settings");

            return notice;
        }

        var choose = ("Choose a model from " + profile.Name + " to begin.", "Choose model");

        return choose;
    }

    internal async Task<bool> CanSendAsync(ChatConversation chat)
    {
        if (_settingsError != null || _issues.ContainsKey(chat.Id))
        {
            await SettingsAsync(state.ConnectionAction == "Open Settings");

            return false;
        }

        var profile = providers.Match(chat.Options);

        if (profile == null || string.IsNullOrWhiteSpace(chat.Options.Model))
        {
            await SettingsAsync();

            return false;
        }

        return true;
    }

    internal async Task SetPlanVisibleAsync(bool visible)
    {
        if (state.Selected == null)
        {
            return;
        }

        var chat = state.Library.Get(state.Selected);

        state.Library.Put(chat with
        {
            Options = chat.Options with
            {
                PlanVisible = visible
            }
        });

        state.UpdateIndicators(state.Library.Get(chat.Id));

        await state.Library.SaveAsync(chat.Id);
    }

    internal async Task UpdateReasoningAsync(string? effort, ProgressDetail progress)
    {
        if (state.Selected == null)
        {
            return;
        }

        var chat = state.Library.Get(state.Selected);

        var options = chat.Options with
        {
            Effort = effort,
            Progress = progress
        };

        state.Library.Put(chat with
        {
            Options = options
        });

        if (state.Runs.TryGetValue(chat.Id, out var run))
        {
            state.UpdateProgress(run.Snapshot(run.LiveStatus), progress);
        }

        await state.Library.SaveAsync(chat.Id);
    }
}
