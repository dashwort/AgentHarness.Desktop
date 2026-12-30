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
