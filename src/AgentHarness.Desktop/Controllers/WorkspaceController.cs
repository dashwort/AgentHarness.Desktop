using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Attachments;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Persistence;
using AgentHarness.Chat.Hosting;
using AgentHarness.Core.Domain;
using AgentHarness.Chat.Presentation;
using AgentHarness.Chat.ConversationState;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using AgentHarness.Desktop.Services;
using AgentHarness.Desktop.WorkspaceState;
using AgentHarness.Desktop.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Controllers;

internal sealed class WorkspaceController
{
    private readonly ProviderSettings _settings;

    private CancellationTokenSource? _probe;

    private string? _settingsError;

    private readonly Dictionary<string, (string Message, string Action)> _issues = [];

    private readonly MainWindow _window;
    private readonly ChatLibrary _library;
    private readonly ProjectStore _projects;
    private WorkspaceProject[] _projectList = [];
    private ChatConversation? _deletedChat;
    private int _deleteVersion;
    private readonly DesktopUiState _uiState;
    private readonly DesktopDialogs _dialogs;
    private readonly DispatcherQueueTimer _timer;
    private readonly Dictionary<string, ChatDraft> _drafts = [];
    private readonly Dictionary<string, ChatExecution> _runs = [];

    private readonly HashSet<string> _checkpoints = [];

    private readonly HashSet<string> _finishing = [];

    private DateTimeOffset _lastCheckpoint = DateTimeOffset.UtcNow;
    private readonly string _home;
    private string _workspace;
    private string? _selected;
    private bool _refreshing;
    private bool _starting;
    private MessageCard? _stream;
    private string? _renderedId;
    private int _renderVersion;
    private int _uiRevision;
    private int _savedUiRevision;
    private bool _savingUi;
    private DateTimeOffset _uiChanged = DateTimeOffset.UtcNow;
    private UIElement? _approvalView;
    private PendingApproval? _shownApproval;

    internal WorkspaceController(MainWindow window)
    {
        _window = window;

        (_home, _workspace) = DesktopPaths.Resolve();

        _library = new(Path.Combine(_home, "conversations"));

        _projects = new(_home);

        _uiState = new(_home);

        _dialogs = new(window);

        _settings = new(_home);

        ReadSettings();

        _timer = window.DispatcherQueue.CreateTimer();

        _timer.Interval = TimeSpan.FromMilliseconds(60);

        _timer.Tick += (_, _) => Drain();
    }

    internal async Task InitializeAsync()
    {
        await _library.LoadAsync(_workspace);

        _projectList = _projects.Load();

        MigrateProjects();

        var preferences = await RestoreUiStateAsync();

        _selected = preferences?.Selected;

        if (_selected == null || !_library.All.Any(chat => chat.Id == _selected))
        {
            _selected = _library.All.FirstOrDefault()?.Id;
        }

        if (_selected == null && _projectList.Length > 0)
        {
            _workspace = _projectList[0].Folder;

            await NewAsync();
        }
        else if (_selected == null)
        {
            RenderList();

            RenderEmpty();
        }
        else
        {
            _workspace = _library.Get(_selected).Workspace;

            RenderList();

            RestoreDraft();

            Render();

            _ = CheckSelectionAsync();
        }

        if (_library.Warnings.Count > 0)
        {
            _window.StatusLabel.Text = "Some saved conversations could not be opened.";
        }

        if (!_uiState.CanSave)
        {
            _window.StatusLabel.Text = "Draft recovery failed. The original draft state has been preserved.";
        }

        _timer.Start();
    }

    private void MigrateProjects()
    {
        foreach (var chat in _library.All)
        {
            if (Directory.Exists(chat.Workspace) && FindProject(chat.Workspace) == null)
            {
                MigrateProject(chat.Workspace);
            }
        }
    }

    private void MigrateProject(string folder)
    {
        try
        {
            bool interactive = _library.All.Where(c => ProjectStore.SameFolder(c.Workspace, folder))
                .All(c => c.Options.LegacyInteractive);

            _projects.AddLegacy(folder, interactive);

            _projectList = _projects.Load();
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException)
        {
            // Keep conversations whose folders cannot be registered.
        }
    }

    internal void Filter()
    {
        if (_selected == null || _refreshing)
        {
            return;
        }

        RenderList();
    }

    internal async Task SelectAsync(object? item)
    {
        if (_refreshing || item is not ProjectNavItem nav)
        {
            return;
        }

        if (nav.IsProject)
        {
            var first = _library.All.FirstOrDefault(chat => ProjectStore.SameFolder(chat.Workspace, nav.Workspace));

            if (first == null)
            {
                StoreDraft();

                _workspace = nav.Workspace;

                _selected = null;

                await NewAsync();

                return;
            }

            nav = nav with
            {
                ChatId = first.Id
            };
        }

        if (nav.ChatId == _selected || nav.ChatId == null)
        {
            RenderList();

            return;
        }

        var chat = _library.Get(nav.ChatId);

        StoreDraft();

        MarkUiChanged();

        _selected = chat.Id;

        _workspace = chat.Workspace;

        RestoreDraft();

        Render();

        if (!_runs.ContainsKey(chat.Id))
        {
            _ = CheckSelectionAsync();
        }
    }

    internal void Render()
    {
        if (_selected == null)
        {
            return;
        }

        var chat = _library.Get(_selected);

        _window.ChatTitle.Text = chat.Title;

        _window.WorkspaceLabel.Text = "Choose folder";

        _window.ModelLabel.Text = ModelName(chat);

        var project = FindProject(chat.Workspace);

        _window.PermissionButton.Content = "Permissions · " + PermissionLabel(project);

        _window.ToolsButton.Content = "Tools";

        _window.Composer.IsEnabled = project != null;

        _window.SendButton.IsEnabled = project != null;

        ShowConnection(chat);

        _window.FooterLabel.Text = chat.Options.Provider + " · " + chat.Options.Window.ToString("N0") + " context";

        RenderWithPosition(chat);

        UpdateIndicators(chat);
    }

    private void RenderWithPosition(ChatConversation chat)
    {
        bool follow = false;

        if (_renderedId != null)
        {
            Draft(_renderedId).ScrollOffset = _window.Transcript.VerticalOffset;

            follow = _renderedId == chat.Id && NearEnd();
        }

        _renderedId = chat.Id;

        int version = ++_renderVersion;

        double offset = Draft(chat.Id).ScrollOffset ?? 0;

        _window.JumpLatest.Visibility = Visibility.Collapsed;

        RenderTranscript(chat);

        _window.DispatcherQueue.TryEnqueue(() =>
        {
            if (version != _renderVersion)
            {
                return;
            }

            _window.Transcript.UpdateLayout();

            double target = follow ? _window.Transcript.ScrollableHeight : offset;

            _window.Transcript.ChangeView(null, target, null, true);
        });
    }

    private bool NearEnd()
    {
        bool near = ChatReadingPosition.NearEnd(_window.Transcript.VerticalOffset, _window.Transcript.ScrollableHeight);

        return near;
    }

    internal void UpdateScrollIndicator()
    {
        MarkUiChanged();

        if (NearEnd())
        {
            _window.JumpLatest.Visibility = Visibility.Collapsed;
        }
    }

    internal void JumpToLatest()
    {
        ScrollBottom();
    }

    internal async Task NewAsync()
    {
        if (FindProject(_workspace) == null)
        {
            await NewProjectAsync();

            return;
        }

        StoreDraft();

        ReadSettings();

        var options = Defaults(_settings.Current.Default);

        var chat = ChatConversation.Create("New chat", _workspace, options.Model) with
        {
            Options = options
        };

        _library.Put(chat);

        await _library.SaveAsync(chat.Id);

        SwitchTo(chat.Id);
    }

    internal async Task SendOrStopAsync(bool stopIfRunning = true)
    {
        if (_selected == null || _starting)
        {
            return;
        }

        if (_runs.TryGetValue(_selected, out var running))
        {
            if (stopIfRunning)
            {
                running.Cancel();
            }

            UpdateIndicators(_library.Get(_selected));

            return;
        }

        if (_runs.Count > 0)
        {
            _window.StatusLabel.Text = "Another chat is running. Stop it before starting a new run.";

            return;
        }

        string text = _window.Composer.Text.Trim();

        var draft = Draft(_selected);

        if (string.IsNullOrWhiteSpace(text) && draft.Files.Count == 0)
        {
            return;
        }

        _starting = true;

        try
        {
            await SendAsync(_selected, text, [.. draft.Files], draft.Editing);
        }
        finally
        {
            _starting = false;
        }
    }

    internal async Task AttachAsync()
    {
        if (_selected == null)
        {
            return;
        }

        string id = _selected;

        var paths = await _dialogs.FilesAsync();

        var draft = Draft(id);

        foreach (var path in paths)
        {
            if (!draft.Files.Contains(path))
            {
                draft.Files.Add(path);

                draft.AttachmentSnapshot = null;
            }
        }

        if (_selected == id)
        {
            RenderAttachments();
        }
    }

    private WorkspaceProject? FindProject(string folder)
    {
        var project = _projectList.FirstOrDefault(p => ProjectStore.SameFolder(p.Folder, folder));

        return project;
    }

    internal WorkspaceProject? CurrentProject
    {
        get
        {
            if (_selected == null)
            {
                return null;
            }

            var project = FindProject(_workspace);

            return project;
        }
    }

    internal IReadOnlyList<Tool> AvailableTools()
    {
        var project = CurrentProject;

        if (project == null)
        {
            Tool[] empty = [];

            return empty;
        }

        var tools = ChatAgentHost.AvailableTools(project.Folder, new ChatModelOptions
        {
            Access = project.Access,
            CommandsEnabled = project.CommandsEnabled,
            ReviewFiles = project.ReviewFiles
        });

        return tools;
    }

    internal async Task NewProjectAsync()
    {
        var folder = await _dialogs.ProjectFolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var project = _projects.Add(folder);

        _projectList = _projects.Load();

        var existing = _library.All.FirstOrDefault(c => ProjectStore.SameFolder(c.Workspace, project.Folder));

        if (existing != null)
        {
            StoreDraft();

            SwitchTo(existing.Id);

            return;
        }

        StoreDraft();

        _workspace = project.Folder;

        _selected = null;

        await NewAsync();
    }

    internal async Task SetAccessAsync(Profile access, bool commands = true)
    {
        var project = CurrentProject;

        if (project == null || _runs.Count > 0)
        {
            return;
        }

        if (access == Profile.FullAccess && !await _dialogs.ConfirmAsync("Enable trusted host access?",
            "Commands and code can access files and services outside this folder using your Windows permissions.",
            "Enable trusted access"))
        {
            return;
        }

        bool commandsEnabled = access == Profile.FullAccess;

        if (access == Profile.Project)
        {
            commandsEnabled = commands;
        }

        _projects.Update(project with
        {
            Access = access,
            CommandsEnabled = commandsEnabled
        });

        _projectList = _projects.Load();

        Render();
    }

    private static string PermissionLabel(WorkspaceProject? project)
    {
        if (project == null)
        {
            return "No project";
        }

        if (project.Access == Profile.FullAccess)
        {
            return "Full access";
        }

        if (project.Access != Profile.Project)
        {
            string access = project.Access.ToString();

            return access;
        }

        string commands = project.CommandsEnabled ? "commands ask" : "commands off";

        string review = project.ReviewFiles ? "review edits" : "auto edits";

        string label = $"Project · {commands} · {review}";

        return label;
    }

    internal void SetReviewFiles(bool review)
    {
        var project = CurrentProject;

        if (project == null || _runs.Count > 0)
        {
            return;
        }

        _projects.Update(project with
        {
            ReviewFiles = review
        });

        _projectList = _projects.Load();

        Render();
    }

    internal void SetTool(string name, bool enabled)
    {
        var project = CurrentProject;

        if (project == null || _runs.Count > 0)
        {
            return;
        }

        var available = AvailableTools().Select(t => t.Name).ToHashSet(StringComparer.Ordinal);

        var selected = project.EnabledTools?.ToHashSet(StringComparer.Ordinal) ?? new(available, StringComparer.Ordinal);

        if (enabled)
        {
            selected.Add(name);
        }
        else
        {
            selected.Remove(name);
        }

        _projects.Update(project with
        {
            EnabledTools = [.. selected]
        });

        _projectList = _projects.Load();
    }

    internal void SetTools(IEnumerable<string> names)
    {
        var project = CurrentProject;

        if (project == null || _runs.Count > 0)
        {
            return;
        }

        _projects.Update(project with
        {
            EnabledTools = [.. names.Distinct(StringComparer.Ordinal)]
        });

        _projectList = _projects.Load();
    }

    internal async Task DeleteNavigationAsync(ProjectNavItem nav)
    {
        if (nav.IsProject)
        {
            await DeleteProjectAsync(nav.Workspace);

            return;
        }

        if (nav.ChatId == null || _runs.ContainsKey(nav.ChatId))
        {
            return;
        }

        var chat = _library.Get(nav.ChatId);

        await _library.DeleteAsync(chat.Id);

        _deletedChat = chat;

        int version = ++_deleteVersion;

        _window.UndoDelete.Visibility = Visibility.Visible;

        _window.StatusLabel.Text = "Chat deleted";

        _ = ExpireUndoAsync(version);

        if (_selected == chat.Id)
        {
            await SelectNextAsync(chat.Workspace);
        }
        else
        {
            RenderList();
        }
    }

    private async Task ExpireUndoAsync(int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));

        if (version == _deleteVersion)
        {
            _deletedChat = null;

            _window.UndoDelete.Visibility = Visibility.Collapsed;
        }
    }

    internal async Task UndoDeleteAsync()
    {
        if (_deletedChat == null)
        {
            return;
        }

        if (FindProject(_deletedChat.Workspace) == null)
        {
            _deletedChat = null;

            _window.UndoDelete.Visibility = Visibility.Collapsed;

            return;
        }

        var chat = _deletedChat with
        {
            Revision = 0
        };

        _library.Put(chat);

        await _library.SaveAsync(chat.Id);

        _deletedChat = null;

        _deleteVersion++;

        _window.UndoDelete.Visibility = Visibility.Collapsed;

        SwitchTo(chat.Id);
    }

    private async Task DeleteProjectAsync(string folder)
    {
        StoreDraft();

        var chats = _library.All.Where(c => ProjectStore.SameFolder(c.Workspace, folder)).ToArray();

        if (chats.Any(c => _runs.ContainsKey(c.Id)))
        {
            _window.StatusLabel.Text = "Stop the running chat before deleting this project.";

            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync("Delete project?",
            "Remove this project and its saved chats? The folder and its files will remain.", "Delete project");

        if (!confirmed)
        {
            return;
        }

        foreach (var chat in chats)
        {
            await _library.DeleteAsync(chat.Id);
        }

        _projects.Remove(folder);

        _projectList = _projects.Load();

        if (_deletedChat != null && ProjectStore.SameFolder(_deletedChat.Workspace, folder))
        {
            _deletedChat = null;

            _deleteVersion++;

            _window.UndoDelete.Visibility = Visibility.Collapsed;
        }

        if (ProjectStore.SameFolder(_workspace, folder))
        {
            await SelectNextAsync(null);
        }
        else
        {
            RenderList();
        }
    }

    private async Task SelectNextAsync(string? folder)
    {
        _selected = null;

        var next = _library.All.FirstOrDefault(c => folder != null && ProjectStore.SameFolder(c.Workspace, folder));

        if (next != null)
        {
            SwitchTo(next.Id);

            return;
        }

        if (folder != null && FindProject(folder) != null)
        {
            _workspace = folder;

            await NewAsync();

            return;
        }

        next = _library.All.FirstOrDefault(c => FindProject(c.Workspace) != null);

        if (next != null)
        {
            SwitchTo(next.Id);

            return;
        }

        RenderList();

        RenderEmpty();
    }

    private void RenderEmpty()
    {
        _window.ChatTitle.Text = "Select a project";

        _window.WorkspaceLabel.Text = "Choose a folder";

        _window.Composer.IsEnabled = false;

        _window.SendButton.IsEnabled = false;

        _window.MessagesPanel.Children.Clear();

        _window.MessagesPanel.Children.Add(Ui.Text("Create a project by selecting a folder.", 20));
    }

    internal ChatModelOptions? SelectedOptions
    {
        get
        {
            if (_selected == null)
            {
                return null;
            }

            var options = _library.Get(_selected).Options;

            return options;
        }
    }

    internal bool IsRunning => _selected != null && _runs.ContainsKey(_selected);

    internal async Task SetPlanVisibleAsync(bool visible)
    {
        if (_selected == null)
        {
            return;
        }

        var chat = _library.Get(_selected);

        _library.Put(chat with
        {
            Options = chat.Options with
            {
                PlanVisible = visible
            }
        });

        UpdateIndicators(_library.Get(chat.Id));

        await _library.SaveAsync(chat.Id);
    }

    internal async Task UpdateReasoningAsync(string? effort, ProgressDetail progress)
    {
        if (_selected == null)
        {
            return;
        }

        var chat = _library.Get(_selected);

        var options = chat.Options with
        {
            Effort = effort,
            Progress = progress
        };

        _library.Put(chat with
        {
            Options = options
        });

        if (_runs.TryGetValue(chat.Id, out var run))
        {
            _stream?.Update(run.Snapshot(run.LiveStatus), progress);
        }

        await _library.SaveAsync(chat.Id);
    }

    internal async Task SettingsAsync(bool manage = true)
    {
        if (_selected == null || _runs.ContainsKey(_selected))
        {
            return;
        }

        string id = _selected;

        var chat = _library.Get(id);

        _probe?.Cancel();

        ReadSettings();

        var form = await _dialogs.SettingsAsync(chat.Options, _settings, manage);

        if (form == null || _selected != id)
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
            await _dialogs.ErrorAsync(error.Message);

            _ = CheckSelectionAsync();

            return;
        }

        _settingsError = null;

        _probe?.Cancel();

        await ChooseAsync(chat, options);
    }

    private void ReadSettings()
    {
        try
        {
            _settings.Load();

            _settingsError = null;
        }
        catch (Exception error)
        {
            _settingsError = "Check appsettings.json. " + error.Message;
        }
    }

    private static ChatModelOptions Defaults(ProviderProfile profile)
    {
        var options = new ChatModelOptions(profile.Provider, profile.Model, profile.Endpoint, profile.Window,
            profile.Think, TokenBudget: profile.TokenBudget)
        {
            CommandMinutes = profile.CommandMinutes,
            RunMinutes = profile.RunMinutes,
            Connection = profile.Name
        };

        return options;
    }

    private async Task ChooseAsync(ChatConversation chat, ChatModelOptions options)
    {
        _issues.Remove(chat.Id);

        var current = _library.Get(chat.Id);

        if (current.Options == options && current.Model == options.Model)
        {
            if (_selected == chat.Id)
            {
                ShowConnection(current);
            }

            return;
        }

        _library.Put(current with
        {
            Options = options,
            Model = options.Model
        });

        await _library.SaveAsync(chat.Id);

        RenderList();

        Render();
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

        bool accepted = await _dialogs.ConfirmAsync("Switch connection?",
            $"Sending another message will share the prior conversation with {options.Connection} at {options.Endpoint}.", "Switch");

        return accepted;
    }

    private void ShowConnection(ChatConversation chat)
    {
        var message = _settingsError;

        string action = "Open Settings";

        if (message == null && _issues.TryGetValue(chat.Id, out var issue))
        {
            message = issue.Message;

            action = issue.Action;
        }

        _window.ConnectionText.Text = message ?? "";

        _window.ConnectionAction.Content = action;

        _window.ConnectionNotice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task CheckSelectionAsync()
    {
        _probe?.Cancel();

        if (_selected == null)
        {
            return;
        }

        if (_settingsError != null)
        {
            ShowConnection(_library.Get(_selected));

            return;
        }

        using var probe = new CancellationTokenSource();

        _probe = probe;

        var chat = _library.Get(_selected);

        try
        {
            await DiscoverAsync(chat, probe.Token);
        }
        catch (Exception error)
        {
            if (!probe.IsCancellationRequested)
            {
                _issues[chat.Id] = (ProviderNotice.Describe(error, chat.Options.Provider), "Open Settings");

                if (_selected == chat.Id)
                {
                    ShowConnection(_library.Get(chat.Id));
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

    private ProviderProfile? Match(ChatModelOptions options)
    {
        var profiles = _settings.Current.Providers;

        var found = profiles.FirstOrDefault(p => p.Name == options.Connection);

        if (found == null && options.Connection == null)
        {
            found = profiles.FirstOrDefault(p => p.Provider == options.Provider && p.Endpoint == options.Endpoint);
        }

        return found;
    }

    private async Task DiscoverAsync(ChatConversation chat, CancellationToken token)
    {
        var profile = Match(chat.Options);

        if (profile == null || profile.Endpoint != chat.Options.Endpoint || profile.Provider != chat.Options.Provider)
        {
            _issues[chat.Id] = ("Choose a connection to continue this conversation.", "Open Settings");

            ShowConnection(chat);

            return;
        }

        _issues[chat.Id] = ("Checking " + profile.Name + "…", "Open Settings");

        ShowConnection(chat);

        using var http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false
        });

        var models = await ModelDiscovery.ListAsync(http, profile, profile.ReadKey(), token);

        token.ThrowIfCancellationRequested();

        if (_selected != chat.Id || _runs.ContainsKey(chat.Id))
        {
            return;
        }

        await SelectAvailableAsync(chat, profile, models);
    }

    private async Task SelectAvailableAsync(ChatConversation chat, ProviderProfile profile, string[] models)
    {
        string wanted = chat.Options.Model;

        if (wanted.Length == 0 && chat.Messages.Length == 0)
        {
            wanted = profile.Model;
        }

        var preference = profile with
        {
            Model = wanted
        };

        var model = preference.SelectModel(models);

        bool missingChoice = chat.Messages.Length > 0 && wanted.Length == 0;

        if (model == null || missingChoice)
        {
            _issues[chat.Id] = Missing(profile, wanted, models);

            ShowConnection(chat);

            return;
        }

        if (profile.Model.Length == 0 && chat.Messages.Length == 0 && chat.Options.Model.Length == 0)
        {
            _settings.Save(preference with
            {
                Model = model
            }, false);
        }

        var current = _library.Get(chat.Id).Options;

        await ChooseAsync(chat, current with
        {
            Model = model,
            Effort = model == current.Model ? current.Effort : null,
            Connection = profile.Name
        });
    }

    private static (string, string) Missing(ProviderProfile profile, string saved, string[] names)
    {
        if (names.Length == 0 && profile.Provider == "ollama" && profile.Address().IsLoopback)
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

    private async Task<bool> CanSendAsync(ChatConversation chat)
    {
        if (_settingsError != null || _issues.ContainsKey(chat.Id))
        {
            await SettingsAsync(_window.ConnectionAction.Content as string == "Open Settings");

            return false;
        }

        var profile = Match(chat.Options);

        if (profile == null || string.IsNullOrWhiteSpace(chat.Options.Model))
        {
            await SettingsAsync();

            return false;
        }

        return true;
    }

    private void RecoverFailure(ChatConversation chat, string status)
    {
        if (!status.StartsWith("Failed", StringComparison.Ordinal))
        {
            return;
        }

        var last = chat.Messages[^2];

        var draft = Draft(chat.Id);

        if (draft.Text.Length == 0 && last.Role == ChatRole.User && draft.Files.Count == 0)
        {
            draft.Text = last.Text;

            draft.Files.Clear();

            draft.Files.AddRange(last.Files ?? []);

            draft.AttachmentSnapshot = last.AttachmentContent;

            draft.Editing = chat.Messages.Length - 2;

            if (_selected == chat.Id)
            {
                RestoreDraft();
            }
        }
    }

    internal async Task FolderAsync()
    {
        if (_selected == null || _runs.ContainsKey(_selected))
        {
            return;
        }

        string id = _selected;

        var folder = await _dialogs.FolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        Paths.RequireSeparate(folder, _home);

        var chat = _library.Get(id);

        _library.Put(chat with
        {
            Workspace = folder
        });

        await _library.SaveAsync(id);

        if (_selected == id)
        {
            _workspace = folder;

            Render();
        }
    }

    internal async Task RenameAsync()
    {
        if (_selected == null)
        {
            return;
        }

        string id = _selected;

        var chat = _library.Get(id);

        var title = await _dialogs.RenameAsync(chat.Title);

        if (title == null)
        {
            return;
        }

        _library.Put(_library.Get(id) with
        {
            Title = title
        });

        await _library.SaveAsync(id);

        RenderList();

        Render();
    }

    internal async Task ExportAsync()
    {
        if (_selected != null)
        {
            await _dialogs.ExportAsync(_library.Get(_selected));
        }
    }

    internal async Task DeleteAsync()
    {
        if (_selected == null || _runs.ContainsKey(_selected))
        {
            return;
        }

        string id = _selected;

        bool confirmed = await _dialogs.ConfirmAsync(DesktopText.Get("DeleteConversationTitle"),
            DesktopText.Get("DeleteConversationNotice"), DesktopText.Get("Delete"));

        if (!confirmed)
        {
            return;
        }

        await _library.DeleteAsync(id);

        _selected = null;

        var next = _library.All.FirstOrDefault();

        if (next == null)
        {
            await NewAsync();
        }
        else
        {
            SwitchTo(next.Id);
        }
    }

    private async Task SendAsync(string id, string text, string[] files, int? editing)
    {
        string sourceId = id;

        string? snapshot = Draft(id).AttachmentSnapshot;

        string attachment = snapshot ?? await ChatAttachmentReader.ReadAsync(files);

        if (_selected != id || _window.Composer.Text.Trim() != text || !Draft(id).Files.SequenceEqual(files))
        {
            return;
        }

        var source = _library.Get(id);

        if (!await CanSendAsync(source))
        {
            return;
        }

        if (editing.HasValue)
        {
            source = await PrepareBranchAsync(source, editing);

            id = source.Id;
        }

        var prior = source;

        var user = new ChatMessage(ChatRole.User, text, files)
        {
            AttachmentContent = attachment
        };

        string title = source.Title;

        if (source.Messages.Length == 0)
        {
            title = Title(text, files);
        }

        var updated = source with
        {
            Title = title,
            Messages = [.. source.Messages, user, new(ChatRole.Assistant, "") { Status = "Running", ModelLabel = ModelName(source) }]
        };

        await BeginAsync(prior, updated, text + attachment);

        ClearDraft(sourceId);

        ClearDraft(id);

        if (_selected == id)
        {
            _window.Composer.Text = "";

            RenderAttachments();
        }
    }

    private void ClearDraft(string id)
    {
        var draft = Draft(id);

        draft.Text = "";

        draft.Files.Clear();

        draft.Editing = null;

        draft.AttachmentSnapshot = null;
    }

    private async Task<ChatConversation> PrepareBranchAsync(ChatConversation source, int? editing)
    {
        int count = editing ?? 0;

        var branch = ChatConversation.Create(source.Title + " · branch", source.Workspace, source.Model) with
        {
            Options = source.Options,
            Messages = source.Messages.Take(count).ToArray()
        };

        _library.Put(branch);

        await _library.SaveAsync(branch.Id);

        SwitchTo(branch.Id);

        var result = _library.Get(branch.Id);

        return result;
    }

    private async Task BeginAsync(ChatConversation prior, ChatConversation updated, string objective, string? resumeId = null)
    {
        if (_runs.Count > 0)
        {
            throw new InvalidOperationException("Another chat is running. Stop it before starting a new run.");
        }

        if (!Directory.Exists(updated.Workspace) || FindProject(updated.Workspace) == null)
        {
            throw new InvalidOperationException("Select an existing project folder before sending.");
        }

        string id = updated.Id;

        string sessionId = resumeId ?? Guid.NewGuid().ToString("N");

        updated = WithSession(updated, sessionId);

        var execution = new ChatExecution(_home, _window.DispatcherQueue,
            () => OnChanged(id), (run, status) => Finish(id, run, status));

        _runs[id] = execution;

        _library.Put(updated);

        try
        {
            await _library.SaveAsync(id);
        }
        catch
        {
            _runs.Remove(id);

            _library.Put(prior);

            throw;
        }

        RenderList();

        Render();

        var project = FindProject(prior.Workspace)
            ?? throw new InvalidOperationException("Select a project folder first.");

        var runChat = prior with
        {
            Options = prior.Options with
            {
                Access = project.Access,
                CommandsEnabled = project.CommandsEnabled,
                ReviewFiles = project.ReviewFiles,
                EnabledTools = project.EnabledTools
            }
        };

        execution.Start(runChat, objective, sessionId, resumeId != null);

        _window.DispatcherQueue.TryEnqueue(ScrollBottom);
    }

    private static ChatConversation WithSession(ChatConversation chat, string sessionId)
    {
        var messages = chat.Messages.ToArray();

        messages[^1] = messages[^1] with
        {
            SessionId = sessionId
        };

        var updated = chat with
        {
            Messages = messages
        };

        return updated;
    }

    private async void Finish(string id, ChatExecution run, string status)
    {
        _finishing.Add(id);

        try
        {
            var chat = _library.Get(id);

            var messages = chat.Messages.ToArray();

            messages[^1] = run.Snapshot(status) with
            {
                ModelLabel = ModelName(chat)
            };

            RecoverFailure(chat, status);

            _library.Put(chat with
            {
                Messages = messages
            });

            await _library.SaveAsync(id);
        }
        catch (Exception error)
        {
            _window.StatusLabel.Text = "Save failed · " + error.Message;
        }
        finally
        {
            _runs.Remove(id);

            _finishing.Remove(id);

            RenderList();

            if (_selected == id)
            {
                Render();
            }
        }
    }

    private void Drain()
    {
        foreach (var run in _runs.Values.ToArray())
        {
            run.Drain();
        }

        if (!_savingUi && _uiRevision != _savedUiRevision && DateTimeOffset.UtcNow - _uiChanged > TimeSpan.FromSeconds(1))
        {
            _ = SaveUiStateAsync();
        }

        if (DateTimeOffset.UtcNow - _lastCheckpoint >= TimeSpan.FromSeconds(3))
        {
            _lastCheckpoint = DateTimeOffset.UtcNow;

            foreach (var pair in _runs.ToArray())
            {
                if (!_finishing.Contains(pair.Key) && _checkpoints.Add(pair.Key))
                {
                    _ = CheckpointAsync(pair.Key, pair.Value);
                }
            }
        }
    }

    private async Task CheckpointAsync(string id, ChatExecution run)
    {
        try
        {
            var chat = _library.Get(id);

            var messages = chat.Messages.ToArray();

            messages[^1] = run.Snapshot("Running");

            _library.Put(chat with
            {
                Messages = messages
            });

            await _library.SaveAsync(id);
        }
        catch (Exception error)
        {
            if (_selected == id)
            {
                _window.StatusLabel.Text = "Checkpoint failed · " + error.Message;
            }
        }
        finally
        {
            _checkpoints.Remove(id);
        }
    }

    private void OnChanged(string id)
    {
        if (_selected != id || !_runs.TryGetValue(id, out var run))
        {
            return;
        }

        bool atBottom = NearEnd();

        var options = _library.Get(id).Options;

        _stream?.Update(run.Snapshot(run.LiveStatus), options.Progress);

        if (atBottom)
        {
            _window.DispatcherQueue.TryEnqueue(ScrollBottom);
        }
        else
        {
            _window.JumpLatest.Visibility = Visibility.Visible;
        }

        RefreshApproval(run.Approval);

        UpdateIndicators(_library.Get(id));
    }

    private void SwitchTo(string id)
    {
        MarkUiChanged();

        _selected = id;

        _workspace = _library.Get(id).Workspace;

        RenderList();

        RestoreDraft();

        Render();

        if (!_runs.ContainsKey(id))
        {
            _ = CheckSelectionAsync();
        }
    }

    private void StoreDraft()
    {
        if (_selected != null)
        {
            Draft(_selected).Text = _window.Composer.Text;
        }
    }

    internal void MarkUiChanged()
    {
        if (_selected == null)
        {
            return;
        }

        _uiRevision++;

        _uiChanged = DateTimeOffset.UtcNow;
    }

    private async Task<ChatUiState?> RestoreUiStateAsync()
    {
        try
        {
            var state = await Task.Run(_uiState.Load);

            if (state == null)
            {
                return null;
            }

            var ids = _library.All.Select(chat => chat.Id).ToHashSet();

            foreach (var saved in state.Drafts.Where(draft => ids.Contains(draft.Id)))
            {
                var draft = Draft(saved.Id);

                draft.Text = saved.Text;

                draft.Files.AddRange(saved.Files);

                draft.AttachmentSnapshot = saved.AttachmentContent;

                draft.ScrollOffset = saved.ScrollOffset;

                draft.Expanded.UnionWith(saved.Expanded);

                int? editing = saved.Editing;

                if (editing >= 0 && editing < _library.Get(saved.Id).Messages.Length)
                {
                    draft.Editing = editing;
                }
            }

            return state;
        }
        catch (Exception error)
        {
            _window.StatusLabel.Text = "Draft recovery failed · " + error.Message;

            return null;
        }
    }

    private ChatUiState CaptureUiState()
    {
        StoreDraft();

        if (_renderedId != null)
        {
            Draft(_renderedId).ScrollOffset = _window.Transcript.VerticalOffset;
        }

        var ids = _library.All.Select(chat => chat.Id).ToHashSet();

        var drafts = _drafts.Where(pair => ids.Contains(pair.Key))
            .Select(pair => SnapshotDraft(pair.Key, pair.Value)).ToArray();

        var state = new ChatUiState(_selected, drafts);

        return state;
    }

    private static ChatDraftSnapshot SnapshotDraft(string id, ChatDraft draft)
    {
        var snapshot = new ChatDraftSnapshot(id, draft.Text, [.. draft.Files], draft.AttachmentSnapshot,
            draft.Editing, draft.ScrollOffset, [.. draft.Expanded]);

        return snapshot;
    }

    private async Task SaveUiStateAsync()
    {
        _savingUi = true;

        int revision = _uiRevision;

        try
        {
            var state = CaptureUiState();

            await Task.Run(() => _uiState.Save(revision, state));
        }
        catch (Exception error)
        {
            _window.StatusLabel.Text = "Draft save failed · " + error.Message;
        }
        finally
        {
            _savedUiRevision = revision;

            _savingUi = false;
        }
    }

    private void RestoreDraft()
    {
        if (_selected == null)
        {
            return;
        }

        _window.Composer.Text = Draft(_selected).Text;

        RenderAttachments();
    }

    private ChatDraft Draft(string id)
    {
        if (!_drafts.TryGetValue(id, out var draft))
        {
            draft = new();

            _drafts[id] = draft;
        }

        return draft;
    }

    private void RenderList()
    {
        _refreshing = true;

        try
        {
            string query = _window.SearchBox.Text.Trim();

            var items = new List<ProjectNavItem>();

            foreach (var project in _projectList)
            {
                var chats = _library.All.Where(c => ProjectStore.SameFolder(c.Workspace, project.Folder)).ToArray();

                bool matches = project.Folder.Contains(query, StringComparison.OrdinalIgnoreCase);

                var visible = chats.Where(c => matches || c.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

                if (!matches && visible.Length == 0)
                {
                    continue;
                }

                string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project.Folder));

                items.Add(new(project.Folder, null, "▱  " + name, project.Folder));

                foreach (var chat in visible)
                {
                    items.Add(new(project.Folder, chat.Id, chat.Title, ModelName(chat)));
                }
            }

            _window.ChatList.ItemsSource = items;

            _window.ChatList.SelectedItem = items.FirstOrDefault(item => item.ChatId != null && item.ChatId == _selected);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void RenderAttachments()
    {
        MarkUiChanged();

        _window.AttachmentPanel.Children.Clear();

        if (_selected == null)
        {
            return;
        }

        var draft = Draft(_selected);

        foreach (var path in draft.Files)
        {
            var chip = Ui.Button(Path.GetFileName(path) + "  ×", () => RemoveFile(path));

            _window.AttachmentPanel.Children.Add(chip);
        }

        if (draft.Editing.HasValue)
        {
            _window.AttachmentPanel.Children.Add(Ui.Button("Editing · cancel", CancelEdit));
        }
    }

    private void RemoveFile(string path)
    {
        if (_selected != null)
        {
            Draft(_selected).Files.Remove(path);

            Draft(_selected).AttachmentSnapshot = null;

            RenderAttachments();
        }
    }

    private void CancelEdit()
    {
        if (_selected != null)
        {
            Draft(_selected).Editing = null;

            Draft(_selected).AttachmentSnapshot = null;

            Draft(_selected).Files.Clear();

            _window.Composer.Text = "";

            RenderAttachments();
        }
    }

    private void RenderTranscript(ChatConversation chat)
    {
        _window.MessagesPanel.Children.Clear();

        _stream = null;

        _approvalView = null;

        _shownApproval = null;

        bool running = _runs.TryGetValue(chat.Id, out var run);

        if (chat.Messages.Length == 0)
        {
            Welcome();

            return;
        }

        for (int index = 0; index < chat.Messages.Length; index++)
        {
            bool stream = running && index == chat.Messages.Length - 1;

            var message = chat.Messages[index];

            if (stream)
            {
                message = run!.Snapshot(run.LiveStatus);
            }

            var card = new MessageCard(message, index, MessageAction, Draft(chat.Id).Expanded, MarkUiChanged, stream, chat.Options.Progress);

            _window.MessagesPanel.Children.Add(card);

            if (stream)
            {
                _stream = card;
            }
        }

        if (running)
        {
            RefreshApproval(run!.Approval);
        }
    }

    private void RefreshApproval(PendingApproval? pending)
    {
        if (ReferenceEquals(pending, _shownApproval))
        {
            return;
        }

        if (_approvalView != null)
        {
            _window.MessagesPanel.Children.Remove(_approvalView);
        }

        _shownApproval = pending;

        _approvalView = null;

        if (pending != null)
        {
            _approvalView = ApprovalView.Create(pending, () => RefreshApproval(null));

            _window.MessagesPanel.Children.Add(_approvalView);

            ScrollBottom();
        }
    }

    private void UpdateIndicators(ChatConversation chat)
    {
        bool running = _runs.TryGetValue(chat.Id, out var run);

        string status = "Ready";

        if (running)
        {
            status = "Generating";

            if (run!.Approval != null)
            {
                status = "Awaiting approval";
            }
        }

        _window.ChatSubtitle.Text = status;

        _window.StatusLabel.Text = status;

        UpdateSendState(running, run);

        bool waiting = run?.Approval != null || status.Contains("awaiting approval", StringComparison.OrdinalIgnoreCase);

        var dot = Ui.Brush("4279E8", "4279E8");

        if (waiting)
        {
            dot = Ui.Brush("D7A449", "936400");
        }

        _window.StatusDot.Fill = dot;

        var message = chat.Messages.LastOrDefault(m => m.Role == ChatRole.Assistant);

        if (running)
        {
            message = run!.Snapshot(status);
        }

        _window.Inspector.Show(message, run?.RunOptions ?? chat.Options);

        ShowPlan(chat.Options.PlanVisible, message?.Plan);
    }

    private void ShowPlan(bool visible, TaskPlan? plan)
    {
        _window.PlanToggle.IsChecked = visible;

        _window.PlanPanel.Children.Clear();

        _window.PlanPanel.Visibility = Visibility.Collapsed;

        if (!visible || plan == null)
        {
            return;
        }

        _window.PlanPanel.Visibility = Visibility.Visible;

        _window.PlanPanel.Children.Add(Ui.Text("Task plan", 14));

        for (int index = 0; index < plan.Items.Length; index++)
        {
            string marker = index.CompareTo(plan.Cursor) switch
            {
                < 0 => "✓",
                0 => "▶",
                _ => "□"
            };

            _window.PlanPanel.Children.Add(Ui.Text(marker + " " + plan.Items[index], 12, true));
        }

        if (plan.Blocker != null)
        {
            _window.PlanPanel.Children.Add(Ui.Text(plan.Blocker, 11, true));
        }
    }

    private void UpdateSendState(bool running, ChatExecution? run)
    {
        _window.SendLabel.Text = running ? "Stop" : "Send";

        _window.SendButton.IsEnabled = CurrentProject != null;

        if (run?.IsStopping == true)
        {
            _window.SendLabel.Text = "Stopping…";

            _window.SendButton.IsEnabled = false;

            _window.ChatSubtitle.Text = "Stopping…";

            _window.StatusLabel.Text = "Stopping…";
        }

        string buttonName = running ? "Stop generation" : "Send message";

        AutomationProperties.SetName(_window.SendButton, buttonName);

        _window.SendGlyph.Glyph = running ? "\uE71A" : "\uE724";
    }

    private void MessageAction(string action, int index)
    {
        if (_selected == null || _runs.ContainsKey(_selected))
        {
            return;
        }

        var chat = _library.Get(_selected);

        if (action == "Edit")
        {
            var draft = Draft(chat.Id);

            draft.Text = chat.Messages[index].Text;

            draft.Editing = index;

            draft.Files.Clear();

            draft.Files.AddRange(chat.Messages[index].Files ?? []);

            draft.AttachmentSnapshot = chat.Messages[index].AttachmentContent;

            _window.Composer.Text = draft.Text;

            RenderAttachments();

            _window.Composer.Focus(FocusState.Programmatic);

            return;
        }

        _ = HandleActionAsync(action, index, chat);
    }

    private async Task HandleActionAsync(string action, int index, ChatConversation chat)
    {
        try
        {
            switch (action)
            {
                case "Branch":
                    await BranchAsync(chat, index);

                    break;
                case "Retry" when index > 0:
                    await RetryAsync(chat, index);

                    break;
                case "Resume" when index > 0:
                    await ResumeAsync(chat, index);

                    break;
            }
        }
        catch (Exception error)
        {
            _window.StatusLabel.Text = "Error · " + error.Message;
        }
    }

    private async Task BranchAsync(ChatConversation chat, int index)
    {
        var branch = chat.BranchAt(index);

        var last = branch.Messages[^1];

        if (last.Role == ChatRole.User)
        {
            branch = branch with
            {
                Messages = branch.Messages[..^1]
            };
        }

        _library.Put(branch);

        await _library.SaveAsync(branch.Id);

        StoreDraft();

        if (last.Role == ChatRole.User)
        {
            Draft(branch.Id).Text = last.Text;

            Draft(branch.Id).Files.AddRange(last.Files ?? []);

            Draft(branch.Id).AttachmentSnapshot = last.AttachmentContent;
        }

        SwitchTo(branch.Id);
    }

    private async Task RetryAsync(ChatConversation chat, int index)
    {
        if (!await CanSendAsync(chat))
        {
            return;
        }

        var user = chat.Messages[index - 1];

        if (user.Role != ChatRole.User)
        {
            return;
        }

        string? status = chat.Messages[index].Status;

        bool needsReview = status?.StartsWith("Interrupted", StringComparison.Ordinal) == true ||
            status?.StartsWith("AmbiguousAction", StringComparison.Ordinal) == true;

        if (needsReview)
        {
            bool confirmed = await _dialogs.ConfirmAsync(DesktopText.Get("ReviewWorkspaceTitle"),
                DesktopText.Get("ReviewWorkspaceNotice"), DesktopText.Get("Reviewed"));

            if (!confirmed)
            {
                return;
            }
        }

        string attachment = user.AttachmentContent ?? "";

        var branch = ChatConversation.Create(chat.Title + " · retry", chat.Workspace, chat.Model) with
        {
            Options = chat.Options,
            Messages = chat.Messages.Take(index).ToArray()
        };

        _library.Put(branch);

        await _library.SaveAsync(branch.Id);

        StoreDraft();

        SwitchTo(branch.Id);

        var prior = _library.Get(branch.Id);

        var updated = prior with
        {
            Messages = [.. prior.Messages, new(ChatRole.Assistant, "") { Status = "Running", ModelLabel = ModelName(prior) }]
        };

        await BeginAsync(prior, updated, user.Text + attachment);
    }

    private async Task ResumeAsync(ChatConversation chat, int index)
    {
        if (index != chat.Messages.Length - 1 || !await CanSendAsync(chat))
        {
            return;
        }

        var response = chat.Messages[index];

        if (response.SessionId == null || chat.Messages[index - 1].Role != ChatRole.User)
        {
            return;
        }

        bool confirmed = await _dialogs.ConfirmAsync(DesktopText.Get("ReviewWorkspaceTitle"),
            DesktopText.Get("ReviewWorkspaceNotice"), DesktopText.Get("Reviewed"));

        if (!confirmed)
        {
            return;
        }

        var messages = chat.Messages.ToArray();

        messages[index] = response with
        {
            Status = "Running",
            Text = ""
        };

        await BeginAsync(chat, chat with
        {
            Messages = messages
        }, chat.Messages[index - 1].ToPrompt(), response.SessionId);
    }

    private void Welcome()
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 50, 0, 0) };

        panel.Children.Add(Ui.Text(DesktopText.Get("WelcomeTitle"), 25));

        panel.Children.Add(Ui.Text(DesktopText.Get("WelcomeNotice"), 15, true));

        foreach (string prompt in new[] { "Review this workspace", "Explain the project architecture", "Find and fix a bug" })
        {
            panel.Children.Add(Ui.Button(prompt, () => _window.Composer.Text = prompt));
        }

        _window.MessagesPanel.Children.Add(panel);
    }

    private void ScrollBottom()
    {
        _window.Transcript.UpdateLayout();

        _window.Transcript.ChangeView(null, _window.Transcript.ScrollableHeight, null, true);

        _window.JumpLatest.Visibility = Visibility.Collapsed;
    }

    internal void StopAll()
    {
        _probe?.Cancel();

        _timer.Stop();

        try
        {
            _uiState.Save(++_uiRevision, CaptureUiState());
        }
        catch (Exception)
        {
            // Closing must still cancel active runs if preferences cannot be saved.
        }

        foreach (var run in _runs.Values)
        {
            run.Cancel();
        }
    }

    private static string ModelName(ChatConversation chat)
    {
        string name = chat.Options.Model;

        if (string.IsNullOrWhiteSpace(name) || !ProviderCatalog.Presets.Any(p => p.Provider == chat.Options.Provider))
        {
            return "Choose model";
        }

        name = (chat.Options.Connection ?? chat.Options.Provider) + " · " + name;

        return name;
    }

    private static string Title(string text, string[] files)
    {
        string title = text.Replace('\n', ' ').Trim();

        if (title.Length == 0 && files.Length > 0)
        {
            title = Path.GetFileName(files[0]);
        }

        if (title.Length > 50)
        {
            title = title[..50] + "…";
        }

        return title;
    }
}
