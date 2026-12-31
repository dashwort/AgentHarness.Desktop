using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Updates;
using AgentHarness.Workspace.WorkspaceState;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.StudioAdapters.Attachments;
using AgentHarness.Desktop.Services;
using AgentHarness.Desktop.Views;
using Microsoft.UI.Dispatching;

using AgentHarness.Workspace.ViewModels;

namespace AgentHarness.Desktop;

internal sealed class WorkspaceComposition
{
    private readonly UpdatePanel _updates;
    private readonly DispatcherQueueTimer _timer;
    private readonly DispatcherQueueTimer _retry;

    internal WorkspaceComposition(MainWindow window)
    {
        var (home, folder) = DesktopPaths.Resolve();

        var services = new StudioProviders(home);

        var projects = new ProjectStore(home);

        var providers = services.Directory;

        var runtime = new ChatRuntime(home);

        var library = new ChatLibrary(new ChatStore(Path.Combine(home, "conversations")));

        State = new(folder, library, providers);

        _updates = new(window, new DesktopUpdates(home), PrepareForUpdate);

        var dialogs = new DesktopDialogs(window, services.Settings, _updates);

        Drafts = new(State, new DesktopUiState(new ChatUiStateStore(home)), dialogs);

        Plans = new(State);

        window.PlanLayout.Click += (_, _) => window.Run(() => Plans.SetPlanExpandedAsync(State.SelectedOptions?.PlanExpanded == false));

        Connections = new(State, dialogs, providers);

        Connections.ReadSettings();

        State.ProviderCheckRequested += CheckProvider;

        Navigation = new(State, projects, dialogs, Drafts, Connections);

        Projects = new(State, projects, dialogs, runtime);

        Conversations = new(State, projects, dialogs, Drafts, Navigation);

        Actions = new(State, Navigation, dialogs, Conversations);

        var runs = new RunViewModel(State, Drafts, operation => window.DispatcherQueue.TryEnqueue(() => operation()), projects, runtime);

        Messages = new(State, dialogs, Drafts, Navigation, runs, Connections, new ChatAttachmentReader());

        Transcript = new(window, State, Drafts, Messages);

        new WorkspaceView(window, State, Drafts, Connections, Navigation, Transcript, Messages).Bind();

        _timer = window.DispatcherQueue.CreateTimer();

        _timer.Interval = TimeSpan.FromMilliseconds(60);

        _timer.Tick += (_, _) => runs.Drain();

        _retry = window.DispatcherQueue.CreateTimer();

        _retry.Interval = TimeSpan.FromSeconds(10);

        _retry.Tick += (_, _) => window.Run(Connections.RetryIfOfflineAsync);
    }

    internal ProjectActions Actions
    {
        get;
    }

    internal WorkspaceViewModel State
    {
        get;
    }

    internal TaskPlanViewModel Plans
    {
        get;
    }

    internal ConnectionViewModel Connections
    {
        get;
    }

    internal NavigationViewModel Navigation
    {
        get;
    }

    internal ProjectViewModel Projects
    {
        get;
    }

    internal ConversationViewModel Conversations
    {
        get;
    }

    internal DraftViewModel Drafts
    {
        get;
    }

    internal MessageViewModel Messages
    {
        get;
    }

    internal TranscriptView Transcript
    {
        get;
    }

    private void CheckProvider()
    {
        _ = Connections.CheckSelectionAsync();
    }

    private bool PrepareForUpdate()
    {
        bool ready = Drafts.PrepareForUpdate();

        return ready;
    }

    internal async Task InitializeAsync()
    {
        bool afterUpdate = Environment.GetCommandLineArgs().Contains("--updated");

        await Navigation.InitializeAsync(afterUpdate);

        _timer.Start();

        _retry.Start();

        _updates.Start();
    }

    internal void StopAll()
    {
        _timer.Stop();

        _retry.Stop();

        _updates.Stop();

        State.ProviderCheckRequested -= CheckProvider;

        Connections.Stop();

        Drafts.StopAll();
    }
}
