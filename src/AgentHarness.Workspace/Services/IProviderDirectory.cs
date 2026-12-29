using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.Services;

internal interface IProviderDirectory
{
    bool Supports(string provider);

    string Describe(Exception error, string provider);

    void Load();

    ChatModelOptions Defaults();

    ProviderChoice? Match(ChatModelOptions options);

    Task<string[]> DiscoverAsync(ProviderChoice choice, CancellationToken token);

    string? SelectModel(ProviderChoice choice, string wanted, string[] models);

    void SaveSelection(ProviderChoice choice, string model);
}
