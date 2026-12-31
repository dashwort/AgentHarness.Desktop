using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ConnectionIssues
{
    private readonly Dictionary<string, (string Message, ProviderAction Action)> _issues = [];

    internal void Set(string id, string message, ProviderAction action)
    {
        _issues[id] = (message, action);
    }

    internal void Remove(string id)
    {
        _issues.Remove(id);
    }

    internal bool ContainsKey(string id)
    {
        bool found = _issues.ContainsKey(id);

        return found;
    }

    internal void Show(WorkspaceViewModel state, string id, string? message)
    {
        ProviderAction action = ProviderAction.Settings;

        if (message == null && _issues.TryGetValue(id, out var issue))
        {
            message = issue.Message;

            action = issue.Action;
        }

        state.ShowConnection(message, action);
    }

    internal bool Retryable(string id)
    {
        _issues.TryGetValue(id, out var issue);

        bool retry = issue.Action is ProviderAction.Retry or ProviderAction.ReplaceModel;

        return retry;
    }

    internal static ProviderAction ActionFor(Exception error)
    {
        bool transient = error switch
        {
            OperationCanceledException or TimeoutException => true,
            HttpRequestException { StatusCode: null } => true,
            HttpRequestException request => (int?)request.StatusCode is 408 or 429 or >= 500,
            _ => false
        };

        var action = transient ? ProviderAction.Retry : ProviderAction.Settings;

        return action;
    }

    internal void Missing(string id, ProviderChoice profile, string saved, string[] names)
    {
        if (names.Length == 0)
        {
            Set(id, "No models available. Retrying…", ProviderAction.Retry);
        }
        else if (saved.Length > 0)
        {
            Set(id, $"{saved} is unavailable on {profile.Name}. Retrying…", ProviderAction.ReplaceModel);
        }
        else
        {
            Set(id, "Choose a model from " + profile.Name + " to begin.", ProviderAction.ChooseModel);
        }
    }
}
