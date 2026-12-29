using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Workspace.Services;

namespace AgentHarness.StudioAdapters;

internal sealed class StudioProviders
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    internal StudioProviders(string home)
    {
        var store = new ProviderSettings(home);

        Settings = new ConnectionSettings(store, Client);

        Directory = new ProviderDirectory(store);
    }

    internal IConnectionSettings Settings
    {
        get;
    }

    internal IProviderDirectory Directory
    {
        get;
    }
}
