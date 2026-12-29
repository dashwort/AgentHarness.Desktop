using AgentHarness.Workspace.Services;
using AgentHarness.Chat.Models;
using AgentHarness.Adapters.Models.Providers;

namespace AgentHarness.StudioAdapters;

internal sealed class ProviderDirectory(ProviderSettings settings) : IProviderDirectory
{
    public bool Supports(string provider)
    {
        bool supported = ProviderCatalog.Presets.Any(p => p.Provider == provider);

        return supported;
    }

    public string Describe(Exception error, string provider)
    {
        string description = ProviderNotice.Describe(error, provider);

        return description;
    }

    public void Load()
    {
        settings.Load();
    }

    public ChatModelOptions Defaults()
    {
        var options = Defaults(settings.Current.Default);

        return options;
    }

    public ProviderChoice? Match(ChatModelOptions options)
    {
        var found = FindProfile(options);

        if (found == null)
        {
            return null;
        }

        var choice = new ProviderChoice(found.Name, found.Provider, found.Model, found.Endpoint, found.Address().IsLoopback);

        return choice;
    }

    private ProviderProfile Resolve(ProviderChoice choice)
    {
        var profile = settings.Current.Providers.Single(p => p.Name == choice.Name && p.Endpoint == choice.Endpoint);

        return profile;
    }

    public async Task<string[]> DiscoverAsync(ProviderChoice choice, CancellationToken token)
    {
        var profile = Resolve(choice);

        using var http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false
        });

        var models = await ModelDiscovery.ListAsync(http, profile, profile.ReadKey(), token);

        return models;
    }

    public string? SelectModel(ProviderChoice choice, string wanted, string[] models)
    {
        var preference = Resolve(choice) with
        {
            Model = wanted
        };

        var selected = preference.SelectModel(models);

        return selected;
    }

    public void SaveSelection(ProviderChoice choice, string model)
    {
        settings.Save(Resolve(choice) with
        {
            Model = model
        }, false);
    }

    private static ChatModelOptions Defaults(ProviderProfile profile)
    {
        var options = new ChatModelOptions(profile.Provider, profile.Model, profile.Endpoint, profile.Window,
            profile.Think, TokenBudget: profile.TokenBudget)
        {
            CommandMinutes = profile.CommandMinutes,
            RunMinutes = profile.RunMinutes,
            Connection = profile.Name
        };

        return options;
    }

    private ProviderProfile? FindProfile(ChatModelOptions options)
    {
        var profiles = settings.Current.Providers;

        var found = profiles.FirstOrDefault(p => p.Name == options.Connection);

        if (found == null && options.Connection == null)
        {
            found = profiles.FirstOrDefault(p => p.Provider == options.Provider && p.Endpoint == options.Endpoint);
        }

        return found;
    }
}
