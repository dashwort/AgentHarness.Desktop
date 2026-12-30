using AgentHarness.Workspace.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests;

internal sealed class TestConnectionSettings : IConnectionSettings
{
    public ConnectionProfile Default { get; } = new();

    public ConnectionProfile[] Profiles => [Default];

    public ConnectionProfile[] Presets => [Default];

    public Task<string[]> DiscoverAsync(ConnectionProfile profile, string key, CancellationToken token)
    {
        var result = Task.FromResult<string[]>(["local"]);

        return result;
    }

    public string Describe(Exception error, string name) => error.Message;

    public void Load() => throw new NotSupportedException();

    public string EnsureFile()
    {
        throw new NotSupportedException();
    }

    public void ValidateName(string name, string? editing) => throw new NotSupportedException();

    public void Save(ConnectionProfile draft, string key, bool makeDefault) => throw new NotSupportedException();
}
