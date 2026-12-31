using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ConnectionViewModel(WorkspaceViewModel state, IWorkspaceDialogs dialogs, IProviderDirectory providers)
{
    private readonly ConnectionIssues _issues = new();

    private readonly ProviderProbe _probe = new();

    private string? _settingsError;

    private bool _configuring;

    internal Task RetryIfOfflineAsync()
    {
        if (_configuring || _probe.Active || state.IsRunning)
        {
            return Task.CompletedTask;
        }

        if (state.Selected == null || !_issues.Retryable(state.Selected))
        {
            return Task.CompletedTask;
        }

        var retry = CheckSelectionAsync();

        return retry;
    }

    internal void Stop()
    {
        _probe.Cancel();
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

        _configuring = true;

        try
        {
            await SettingsForChatAsync(state.Selected, manage);
        }
        finally
        {
            _configuring = false;
        }
    }

    private async Task SettingsForChatAsync(string id, bool manage)
    {
        if (state.Runs.ContainsKey(id))
        {
            return;
        }

        var chat = state.Library.Get(id);

        _probe.Cancel();

        ReadSettings();

        var form = await dialogs.SettingsAsync(chat.Options, manage);

        if (form == null || state.Selected != id)
        {
            ReadSettings();

            _ = CheckSelectionAsync();

            return;
        }

        if (manage && form.Value.Connection != chat.Options.Connection)
        {
            await SaveProfileAsync(form);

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

        _probe.Cancel();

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

        await SaveProfileAsync(form);
    }

    private async Task SaveProfileAsync(SettingsSelection form)
    {
        try
        {
            form.Persist();

            ReadSettings();

            state.Report("Saved connection · " + form.Value.Connection);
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
        _issues.Show(state, chat.Id, _settingsError);
    }

    internal Task CheckSelectionAsync()
    {
        if (state.SelectedChat is not { } chat)
        {
            _probe.Cancel();

            return Task.CompletedTask;
        }

        if (_settingsError != null)
        {
            _probe.Cancel();

            ShowConnection(chat);

            return Task.CompletedTask;
        }

        var check = _probe.StartAsync(chat, DiscoverAsync, ShowError);

        return check;
    }

    private void ShowError(ChatConversation chat, Exception error)
    {
        var action = ConnectionIssues.ActionFor(error);

        _issues.Set(chat.Id, providers.Describe(error, chat.Options.Provider), action);

        if (state.Selected == chat.Id)
        {
            ShowConnection(chat);
        }
    }

    private async Task DiscoverAsync(ChatConversation chat, CancellationToken token)
    {
        var profile = providers.Match(chat.Options);

        if (profile == null || profile.Endpoint != chat.Options.Endpoint || profile.Provider != chat.Options.Provider)
        {
            _issues.Set(chat.Id, "Choose a connection to continue this conversation.", ProviderAction.Settings);

            ShowConnection(chat);

            return;
        }

        _issues.Set(chat.Id, "Checking " + profile.Name + "…", ProviderAction.Retry);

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
            _issues.Missing(chat.Id, profile, wanted, models);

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

    internal async Task<ChatConversation?> ReadyChatAsync(string id)
    {
        if (state.Selected != id)
        {
            return null;
        }

        if (_settingsError == null && _issues.Retryable(id))
        {
            await (_probe.Pending(id) ?? CheckSelectionAsync());

            if (state.Selected != id || _issues.ContainsKey(id))
            {
                return null;
            }
        }

        if (_settingsError != null || _issues.ContainsKey(id))
        {
            await SettingsAsync(state.ConnectionAction == ProviderAction.Settings);

            return null;
        }

        var chat = state.Library.Get(id);

        if (providers.Match(chat.Options) == null || string.IsNullOrWhiteSpace(chat.Options.Model))
        {
            await SettingsAsync();

            return null;
        }

        return chat;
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
