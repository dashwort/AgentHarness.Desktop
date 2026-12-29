using AgentHarness.Workspace.Models;

namespace AgentHarness.Workspace.Services;

internal interface IConnectionSettings
{
    ConnectionProfile[] Presets
    {
        get;
    }

    ConnectionProfile[] Profiles
    {
        get;
    }

    ConnectionProfile Default
    {
        get;
    }

    void Load();

    string EnsureFile();

    void ValidateName(string name, string? editing);

    Task<string[]> DiscoverAsync(ConnectionProfile profile, string key, CancellationToken token);

    Task DownloadAsync(ConnectionProfile profile, string tag, IProgress<string> progress, CancellationToken token);

    void Save(ConnectionProfile draft, string key, bool makeDefault);

    string Describe(Exception error, string name);
}
