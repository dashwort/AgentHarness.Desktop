namespace AgentHarness.Workspace.Models;

internal sealed record ConnectionProfile(string Name = "Ollama", string Provider = "ollama",
    string Endpoint = "http://localhost:11434", string Model = "", string? EnvironmentKey = null,
    string? Credential = null, string? KeyEndpoint = null)
{
    internal int CommandMinutes { get; init; } = 20;

    internal int RunMinutes { get; init; } = 60;

    internal int Window { get; init; } = 32768;

    internal int TokenBudget { get; init; } = 250000;

    internal bool Think
    {
        get; init;
    }

    internal ConnectionProfile AtAddress(string address, string environment, bool newKey)
    {
        string endpoint = address.Trim().TrimEnd('/');

        string variable = environment.Trim();

        bool changed = endpoint != Endpoint;

        if (changed && variable.Length > 0 && variable == EnvironmentKey)
        {
            throw new ArgumentException("Clear the old environment variable before changing the address.");
        }

        bool replace = newKey || changed || variable != (EnvironmentKey ?? "");

        bool clear = newKey || variable.Length == 0;

        var result = this with
        {
            Endpoint = endpoint,
            Credential = replace ? null : Credential,
            EnvironmentKey = clear ? null : variable,
            KeyEndpoint = endpoint
        };

        return result;
    }

    internal string? SelectModel(string[] names)
    {
        if (Model.Length == 0 && names.Length == 1)
        {
            var only = names[0];

            return only;
        }

        bool found = names.Contains(Model);

        var selected = found ? Model : null;

        return selected;
    }
}
