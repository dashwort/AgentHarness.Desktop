using AgentHarness.Workspace.Services;
using AgentHarness.Composition;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.StudioAdapters.Hosting;

/// <summary>Composes the existing agent runtime for a conversation turn.</summary>
internal sealed class ChatAgentHost(string home, ApprovalGate approvals, Func<HttpMessageHandler>? handler = null) : IChatSession
{
    public State? InterruptedState
    {
        get; private set;
    }

    /// <summary>Displays transient shell output outside model context and session storage.</summary>
    public Action<string>? OnCommandOutput
    {
        get; init;
    }

    /// <summary>Forwards local model display output directly to the live chat, bypassing the session recorder.</summary>
    public Func<string, CancellationToken, ValueTask>? OnThinking
    {
        get; init;
    }

    /// <summary>Runs a new turn using the selected workspace and model.</summary>
    public Task<State> RunAsync(ChatConversation chat, string objective, ChatModelOptions options,
        IExecutionObserver observer, CancellationToken token = default)
    {
        var task = RunSessionAsync(chat, new(ChatRole.User, objective), options, observer, Guid.NewGuid().ToString("N"), false, token);

        return task;
    }

    /// <summary>Runs or resumes a named private session.</summary>
    public async Task<State> RunSessionAsync(ChatConversation chat, ChatMessage objective, ChatModelOptions options,
        IExecutionObserver observer, string sessionId, bool resume, CancellationToken token = default)
    {
        InterruptedState = null;

        WorkspacePaths.RequireSeparate(chat.Workspace, home);

        string id = sessionId;

        var runtime = Configure(chat.Workspace, home, options, approvals, OnCommandOutput);

        using var transport = handler?.Invoke() ?? new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        using var http = new HttpClient(transport) { Timeout = Timeout.InfiniteTimeSpan };

        var model = CreateModel(http, options);

        await using var session = await new RuntimeFactory(runtime).ComposeAsync(id, model, token, observer);

        var request = new Request(id, objective.ToPrompt(), options.CreateLimits())
        {
            Conversation = PriorTurns(chat.Messages),
            Planning = PlanningMode.BeforeWork,
            Requirements = [.. RequiredChecks(objective.Text)]
        };

        var result = await ExecuteAsync(session, request, resume, token);

        return result;
    }

    private async Task<State> ExecuteAsync(RuntimeSession session, Request request, bool resume, CancellationToken token)
    {
        try
        {
            if (resume)
            {
                var resumed = await session.Runner.ResumeAsync(request.Id, token);

                return resumed;
            }

            var result = await session.Runner.RunAsync(request, token);

            return result;
        }
        catch (Exception failure)
        {
            try
            {
                InterruptedState = await session.InspectAsync(request.Id, CancellationToken.None);
            }
            catch (Exception inspection)
            {
                throw new AggregateException(failure, inspection);
            }

            throw;
        }
    }

    private static IEnumerable<VerificationRequirement> RequiredChecks(string text)
    {
        using var reader = new StringReader(text);

        const string prefix = "/check";

        while (reader.ReadLine() is string line && line.StartsWith(prefix, StringComparison.Ordinal))
        {
            if (line.Length > prefix.Length && !char.IsWhiteSpace(line[prefix.Length]))
            {
                yield break;
            }

            string command = line[prefix.Length..].Trim();

            if (command.Length == 0)
            {
                throw new ArgumentException("Specify a command after /check.");
            }

            yield return new(command);
        }
    }

    internal static RuntimeOptions Configure(string folder, string storage, ChatModelOptions options,
        ApprovalGate? gate, Action<string>? progress)
    {
        var view = gate ?? new ApprovalGate();

        bool interactive = gate == null || view.HasView;

        var adapter = new ApprovalAdapter(view);

        var runtime = new RuntimeOptions(folder, storage, PermissionsFor(options), options.CreateLimits(),
            [Path.Combine(folder, ".agents", "skills")])
        {
            Confirm = interactive ? adapter.ConfirmAsync : null,
            EnabledTools = options.EnabledTools,
            CommandSeconds = options.CommandMinutes * 60,
            CommandProgress = progress
        };

        return runtime;
    }

    private static Permissions PermissionsFor(ChatModelOptions options)
    {
        Permissions permissions = options.Access switch
        {
            Profile.Project => new(Profile.Project, CommandsEnabled: options.CommandsEnabled, ReviewFiles: options.ReviewFiles),
            Profile.ReadOnly => new(Profile.ReadOnly),
            Profile.FullAccess => new(Profile.FullAccess),
            _ => throw new ArgumentException("Unknown project access mode.")
        };

        return permissions;
    }

    private static System.Collections.Immutable.ImmutableArray<Message> PriorTurns(ChatMessage[] messages)
    {
        var turns = new List<Message>();

        for (int index = 0; index + 1 < messages.Length; index += 2)
        {
            var user = messages[index];

            var assistant = messages[index + 1];

            if (user.Role == ChatRole.User && assistant.Role == ChatRole.Assistant &&
                !string.IsNullOrWhiteSpace(assistant.Text))
            {
                turns.Add(new("user", user.ToPrompt()));

                turns.Add(new("assistant", ChatOutcome.ForHistory(assistant)));
            }
        }

        System.Collections.Immutable.ImmutableArray<Message> result = [.. turns];

        return result;
    }

    private IModelProvider CreateModel(HttpClient http, ChatModelOptions options)
    {
        options.Validate();

        var profile = new ProviderConnection(home, options.Provider, options.Endpoint, options.Model, options.Connection);

        var caps = new Capabilities(options.Model, Window: options.Window);

        string level = options.SelectedEffort;

        bool enabled = level is not ("off" or "none" or "automatic");

        string? effort = level switch
        {
            "automatic" when profile.Provider == "ollama" => "automatic",
            "on" or "off" or "automatic" => null,
            _ => level
        };

        bool useEnvironment = options.CanUseOpenAiKey && options.Connection == null;

        var model = profile.Connect(http, caps, enabled, effort, options.CanUseOpenAiKey, OnThinking, useEnvironment);

        return model;
    }
}
