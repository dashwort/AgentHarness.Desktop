using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public sealed class UpdateRestartTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReopenOnlyAfterUpdateAndKeepUnsentDraft(bool updated)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string home = root.CreateSubdirectory("home").FullName;

            var first = Create(home);

            var project = new ProjectStore(home).Add(root.CreateSubdirectory("project").FullName);

            await first.Navigation.InitializeAsync();

            await first.Navigation.NewInAsync(project.Folder);

            first.Connections.Stop();

            first.State.Composer = "pending follow-up";

            Assert.True(first.Drafts.PrepareForUpdate());

            var next = Create(home);

            await next.Navigation.InitializeAsync(updated);

            next.Connections.Stop();

            Assert.Equal(first.State.Selected, next.State.Selected);

            Assert.Equal("pending follow-up", next.State.Composer);

            Assert.Equal(!updated, next.Navigation.ProjectLibrary.Visible);

            next.State.Queue.Add(new(next.State.Selected!, new(ChatRole.User, "queued"), project));

            Assert.False(next.Drafts.PrepareForUpdate());
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task DoNotRestartWhenDraftCannotBeSaved()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var app = Create(root.FullName);

            await app.Navigation.InitializeAsync(true);

            Assert.True(app.Navigation.ProjectLibrary.Visible);

            File.WriteAllText(Path.Combine(root.FullName, "ui-state.json"), "another writer");

            Assert.Throws<IOException>(() => app.Drafts.PrepareForUpdate());
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static (WorkspaceViewModel State, DraftViewModel Drafts, ConnectionViewModel Connections, NavigationViewModel Navigation) Create(string home)
    {
        var store = new ProjectStore(home);

        var providers = new ProviderDirectory(new ProviderSettings(home));

        var state = new WorkspaceViewModel(home, new ChatLibrary(new ChatStore(Path.Combine(home, "chats"))), providers);

        var dialogs = new PausedDialogs();

        var drafts = new DraftViewModel(state, new DesktopUiState(new ChatUiStateStore(home)), dialogs);

        var connections = new ConnectionViewModel(state, dialogs, providers);

        var navigation = new NavigationViewModel(state, store, dialogs, drafts, connections);

        var setup = (state, drafts, connections, navigation);

        return setup;
    }
}
