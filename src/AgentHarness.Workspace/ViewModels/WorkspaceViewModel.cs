using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

using AgentHarness.Workspace.Controllers;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class WorkspaceViewModel(string folder, ChatLibrary library, IProviderDirectory providers)
{
    internal IProviderDirectory Providers => providers;

    internal ChatLibrary Library => library;

    internal List<QueuedMessage> Queue { get; } = [];

    internal HashSet<string> PausedQueues { get; } = [];

    internal Dictionary<string, ChatExecution> Runs { get; } = [];

    internal string Workspace { get; set; } = folder;

    internal WorkspaceProject[] Projects { get; set; } = [];

    internal string? Selected
    {
        get; set;
    }

    internal bool Refreshing
    {
        get; set;
    }

    internal string Composer
    {
        get => field;
        set
        {
            if (value == field)
            {
                return;
            }

            field = value;

            ComposerChanged?.Invoke(value);
        }
    } = "";

    internal event Action<string>? ComposerChanged;

    internal ProviderAction ConnectionAction
    {
        get; private set;
    }

    internal event Action<string?, ProviderAction>? ConnectionChanged;

    internal void ShowConnection(string? message, ProviderAction action)
    {
        ConnectionAction = action;

        ConnectionChanged?.Invoke(message, action);
    }

    internal event Action? ProviderCheckRequested;

    internal void RequestProviderCheck()
    {
        ProviderCheckRequested?.Invoke();
    }

    internal event Action? ConversationChanged;

    internal void Refresh()
    {
        ConversationChanged?.Invoke();
    }

    internal event Action? NavigationChanged;

    internal void RefreshList()
    {
        NavigationChanged?.Invoke();
    }

    internal event Action? Cleared;

    internal void Clear()
    {
        Cleared?.Invoke();
    }

    internal event Action? AttachmentsChanged;

    internal void RefreshAttachments()
    {
        AttachmentsChanged?.Invoke();
    }

    internal event Action? SavingPosition;

    internal void CapturePosition()
    {
        SavingPosition?.Invoke();
    }

    internal event Action? FocusRequested;

    internal void FocusComposer()
    {
        FocusRequested?.Invoke();
    }

    internal event Action? ScrollRequested;

    internal void ScrollToEnd()
    {
        ScrollRequested?.Invoke();
    }

    internal event Action<string>? RunChanged;

    internal void NotifyRunChanged(string id)
    {
        RunChanged?.Invoke(id);
    }

    internal event Action<ChatMessage, ProgressDetail>? ProgressChanged;

    internal void UpdateProgress(ChatMessage message, ProgressDetail progress)
    {
        ProgressChanged?.Invoke(message, progress);
    }

    internal event Action<ChatConversation>? IndicatorsChanged;

    internal void UpdateIndicators(ChatConversation chat)
    {
        IndicatorsChanged?.Invoke(chat);
    }

    internal event Action<string>? StatusChanged;

    internal void Report(string status)
    {
        StatusChanged?.Invoke(status);
    }

    internal event Action<bool>? UndoChanged;

    internal void ShowUndo(bool visible)
    {
        UndoChanged?.Invoke(visible);
    }

    internal WorkspaceProject? FindProject(string folder)
    {
        var project = Projects.FirstOrDefault(p => !p.Archived && WorkspaceProject.SameFolder(p.Folder, folder));

        return project;
    }

    internal WorkspaceProject? CurrentProject
    {
        get
        {
            if (Selected == null)
            {
                return null;
            }

            var project = FindProject(Workspace);

            return project;
        }
    }

    internal ChatModelOptions? SelectedOptions
    {
        get
        {
            if (Selected == null)
            {
                return null;
            }

            var options = Library.Get(Selected).Options;

            return options;
        }
    }

    internal ChatConversation? SelectedChat
    {
        get
        {
            if (Selected == null)
            {
                return null;
            }

            var chat = Library.Get(Selected);

            return chat;
        }
    }

    internal string ModelLabel(ChatConversation chat)
    {
        string label = ConversationLabels.ModelName(chat, Providers);

        return label;
    }

    internal string PermissionLabel => "Permissions · " + ConversationLabels.PermissionLabel(CurrentProject);

    internal RunPresentation Present(ChatConversation chat)
    {
        var run = Runs.GetValueOrDefault(chat.Id);

        string status = run?.LiveStatus ?? Library.SaveError(chat.Id) ?? "Ready";

        var message = run?.Snapshot(status) ?? chat.Messages.LastOrDefault(item => item.Role == ChatRole.Assistant);

        var button = new SendButtonViewModel(FindProject(chat.Workspace) != null, run != null, run?.IsStopping == true);

        var presentation = new RunPresentation(message, run?.RunOptions ?? chat.Options, run?.Approval, status, button);

        return presentation;
    }

    internal bool IsRunning => Selected != null && Runs.ContainsKey(Selected);
}
