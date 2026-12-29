using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Workspace.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.StudioAdapters;

internal sealed class ConnectionSettings(ProviderSettings store, HttpClient client) : IConnectionSettings
{
    public ConnectionProfile[] Presets { get; } = ProviderCatalog.Presets.Select(FromProvider).ToArray();

    public ConnectionProfile[] Profiles => store.Current.Providers.Select(FromProvider).ToArray();

    public ConnectionProfile Default => FromProvider(store.Current.Default);

    public void Load()
    {
        store.Load();
    }

    public string EnsureFile()
    {
        if (!File.Exists(store.FilePath))
        {
            store.Save(store.Current.Default);
        }

        return store.FilePath;
    }

    public void ValidateName(string name, string? editing)
    {
        store.Current.ValidateName(name, editing);
    }

    public string Describe(Exception error, string name)
    {
        var message = ProviderNotice.Describe(error, name);

        return message;
    }

    public async Task<string[]> DiscoverAsync(ConnectionProfile profile, string key, CancellationToken token)
    {
        var provider = ToProvider(profile);

        string? secret = key;

        if (key.Length == 0)
        {
            secret = provider.ReadKey();
        }

        var names = await ModelDiscovery.ListAsync(client, provider, secret, token);

        return names;
    }

    public async Task DownloadAsync(ConnectionProfile profile, string tag, IProgress<string> progress, CancellationToken token)
    {
        await OllamaDownload.PullAsync(client, ToProvider(profile), tag, progress, token);
    }

    public void Save(ConnectionProfile draft, string key, bool makeDefault)
    {
        var profile = ToProvider(draft);

        string? id = null;

        if (key.Length > 0)
        {
            id = ProviderCredentials.Store(profile.Address(), key);

            profile = profile with
            {
                Credential = id
            };
        }

        try
        {
            store.Save(profile, makeDefault);
        }
        catch
        {
            if (id != null)
            {
                ProviderCredentials.Remove(id, profile.Address());
            }

            throw;
        }
    }

    private static ProviderProfile ToProvider(ConnectionProfile profile)
    {
        var value = new ProviderProfile(profile.Name, profile.Provider, profile.Endpoint, profile.Model,
            profile.EnvironmentKey, profile.Credential, profile.KeyEndpoint)
        {
            Window = profile.Window,
            Think = profile.Think,
            CommandMinutes = profile.CommandMinutes,
            RunMinutes = profile.RunMinutes,
            TokenBudget = profile.TokenBudget
        };

        return value;
    }

    private static ConnectionProfile FromProvider(ProviderProfile profile)
    {
        var value = new ConnectionProfile(profile.Name, profile.Provider, profile.Endpoint, profile.Model,
            profile.EnvironmentKey, profile.Credential, profile.KeyEndpoint)
        {
            Window = profile.Window,
            Think = profile.Think,
            CommandMinutes = profile.CommandMinutes,
            RunMinutes = profile.RunMinutes,
            TokenBudget = profile.TokenBudget
        };

        return value;
    }
}
