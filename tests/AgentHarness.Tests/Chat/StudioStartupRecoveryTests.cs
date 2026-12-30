using AgentHarness.Adapters.Models.Providers;
using AgentHarness.StudioAdapters;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.WorkspaceState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class StudioStartupRecoveryTests
{
    [Fact]
    public async Task AddingAnUnrelatedProviderDoesNotSwitchTheOpenChat()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string home = Path.Combine(root.FullName, "settings");

            var store = new ProjectStore(home);

            var project = store.Add(root.CreateSubdirectory("project").FullName);

            var providers = new ProviderDirectory(new ProviderSettings(home));

            var state = new WorkspaceViewModel(home, new ChatLibrary(new ChatStore(Path.Combine(home, "chats"))), providers);

            var dialogs = new PausedDialogs();

            var drafts = new DraftViewModel(state, new DesktopUiState(new ChatUiStateStore(home)), dialogs);

            var connections = new ConnectionViewModel(state, dialogs, providers);

            var nav = new NavigationViewModel(state, store, dialogs, drafts, connections);

            await nav.InitializeAsync();

            await nav.NewInAsync(project.Folder);

            var original = state.SelectedChat!.Options;

            bool saved = false;

            dialogs.Selection = new(original with
            {
                Connection = "Other",
                Model = "remote"
            }, false, () => saved = true);

            await connections.SettingsAsync();

            connections.Stop();

            Assert.True(saved);

            Assert.Equal(original, state.SelectedChat.Options);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task ProjectLibraryKeepsChatsGroupedThroughRenamePinAndArchive()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string home = Path.Combine(root.FullName, "settings");

            var store = new ProjectStore(home);

            store.Add(root.CreateSubdirectory("first").FullName);

            var second = store.Add(root.CreateSubdirectory("second").FullName);

            var providers = new ProviderDirectory(new ProviderSettings(home));

            var state = new WorkspaceViewModel(home, new ChatLibrary(new ChatStore(Path.Combine(home, "chats"))), providers);

            var dialogs = new PausedDialogs();

            var drafts = new DraftViewModel(state, new DesktopUiState(new ChatUiStateStore(home)), dialogs);

            var connections = new ConnectionViewModel(state, dialogs, providers);

            var nav = new NavigationViewModel(state, store, dialogs, drafts, connections);

            await nav.InitializeAsync();

            Assert.True(nav.ProjectLibrary.Visible);

            Assert.Empty(state.Library.All);

            Assert.Equal("second", nav.Items("")[1].ToString());

            Assert.Equal(2, nav.ProjectLibrary.Cards("").Count);

            await nav.NewInAsync(second.Folder);

            connections.Stop();

            Assert.False(nav.ProjectLibrary.Visible);

            Assert.Equal(second.Folder, state.SelectedChat!.Workspace);

            VerifyManagement(nav, store, state);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static void VerifyManagement(NavigationViewModel nav, ProjectStore store, WorkspaceViewModel state)
    {
        var first = state.Projects[0];

        var second = state.Projects[1];

        nav.ProjectLibrary.Change(second, second with
        {
            DisplayName = "Studio",
            Pinned = true
        });

        Assert.Equal("Studio", nav.Items("")[0].Title);

        Assert.Equal(state.Selected, nav.Items("Studio")[1].ChatId);

        nav.ProjectLibrary.Toggle(second.Folder);

        Assert.Equal(2, nav.Items("").Count);

        Assert.Equal(2, nav.Items("New chat").Count);

        var pinned = store.Load().Single(project => project.Pinned);

        nav.ProjectLibrary.Change(pinned, pinned with
        {
            Archived = true
        });

        Assert.Null(state.Selected);

        Assert.Equal(first.Folder, Assert.Single(nav.Items("")).Workspace);

        Assert.Single(state.Library.All);

        var archived = store.Load().Single(project => project.Archived);

        nav.ProjectLibrary.Change(archived, archived with
        {
            Archived = false
        });

        Assert.Equal(2, nav.Items("Studio").Count);
    }

    [Fact]
    public async Task UnsupportedProjectsOfferRecoveryAndAllowRetry()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            const string original = """{"Version":99,"Projects":[]}""";

            File.WriteAllText(path, original);

            var providers = new ProviderDirectory(new ProviderSettings(root.FullName));

            var state = new WorkspaceViewModel(root.FullName, new ChatLibrary(new ChatStore(root.FullName)), providers);

            var dialogs = new PausedDialogs();

            dialogs.Decision.SetResult(false);

            var drafts = new DraftViewModel(state, new DesktopUiState(new ChatUiStateStore(root.FullName)), dialogs);

            var navigation = new NavigationViewModel(state, new ProjectStore(root.FullName), dialogs, drafts,
                new ConnectionViewModel(state, dialogs, providers));

            await navigation.InitializeAsync();

            Assert.Contains("Back up", dialogs.Notice);

            Assert.Empty(state.Projects);

            await navigation.NewProjectAsync();

            Assert.Equal(original, File.ReadAllText(path));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void ResetBacksUpInvalidSettingsAndRefusesHealthySettings()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            const string original = """{"Version":99,"Projects":[]}""";

            File.WriteAllText(path, original);

            var store = new ProjectStore(root.FullName);

            store.ResetInvalidSettings();

            Assert.Empty(store.Load());

            Assert.Contains(root.GetFiles("*.bak"), file => File.ReadAllText(file.FullName) == original);

            Assert.Throws<InvalidOperationException>(() => store.ResetInvalidSettings());
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task SettingsRemainAvailableWithoutASelectedChat()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var providers = new ProviderDirectory(new ProviderSettings(root.FullName));

            var state = new WorkspaceViewModel(root.FullName, new ChatLibrary(new ChatStore(root.FullName)), providers);

            var dialogs = new PausedDialogs();

            var connections = new ConnectionViewModel(state, dialogs, providers);

            await connections.SettingsAsync();

            Assert.True(dialogs.SettingsRequested);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0path")]
    public void InvalidProjectFoldersRemainRecoverable(string folder)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            string original = System.Text.Json.JsonSerializer.Serialize(new
            {
                Version = 3,
                Projects = new[] { new { Folder = folder, Access = "Project", CommandsEnabled = false, ReviewFiles = true } }
            });

            File.WriteAllText(path, original);

            Assert.Throws<InvalidDataException>(() => new ProjectStore(root.FullName).Load());

            Assert.Equal(original, File.ReadAllText(path));
        }
        finally
        {
            root.Delete(true);
        }
    }

}
