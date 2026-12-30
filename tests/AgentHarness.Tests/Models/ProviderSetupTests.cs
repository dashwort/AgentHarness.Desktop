using AgentHarness.Adapters.Models.Providers;
using AgentHarness.StudioAdapters;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests.Models;

public sealed class ProviderSetupTests
{
    [Theory]
    [InlineData("http://127.0.0.1:1234/v1")]
    [InlineData("https://models.example.org/v1")]
    public async Task DiscoverThenSaveOnlyTheSelectedApiConnection(string endpoint)
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ProviderSettings(folder.FullName);

            var handler = new DiscoveryHandler("""{"data":[{"id":"first"},{"id":"second"}]}""");

            using var client = new HttpClient(handler);

            var settings = new ConnectionSettings(store, client);

            var model = new SettingsViewModel(new(), settings, true);

            var preset = settings.Presets.Single(item => item.Provider == "compatible");

            model.Select(preset);

            var profile = preset with
            {
                Name = "Office",
                Endpoint = endpoint
            };

            model.Update(profile, "", false, -1);

            model.ValidateDraft();

            await model.RefreshAsync();

            Assert.Equal(endpoint + "/models", handler.Request!.RequestUri!.AbsoluteUri);

            Assert.Throws<ArgumentException>(model.Commit);

            model.Update(profile with
            {
                Model = "second"
            }, "", false, -1);

            model.Commit();

            Assert.False(File.Exists(store.FilePath));

            model.Persist();

            var result = store.Load();

            Assert.Equal("Ollama", result.DefaultProvider);

            Assert.Equal("second", result.Providers.Single(item => item.Name == "Office").Model);

            Assert.Throws<ArgumentException>(model.ValidateDraft);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
