using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Adapters.Models;
using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SessionStorage;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Adapters.Tools;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Chat.Hosting;

/// <summary>Composes the existing agent runtime for a conversation turn.</summary>
public sealed class ChatAgentHost(string home, ApprovalGate approvals, Func<HttpMessageHandler>? handler = null)
{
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
        var task = RunSessionAsync(chat, objective, options, observer, Guid.NewGuid().ToString("N"), false, token);

        return task;
    }

    /// <summary>Runs or resumes a named private session.</summary>
    public async Task<State> RunSessionAsync(ChatConversation chat, string objective, ChatModelOptions options,
        IExecutionObserver observer, string sessionId, bool resume, CancellationToken token = default)
    {
        Paths.RequireSeparate(chat.Workspace, home);

        var sessions = new Sessions(Path.Combine(home, "sessions"));

        string id = sessionId;

        var tools = WorkspaceTools(chat.Workspace, options, approvals, sessions.Folder(id), OnCommandOutput);

        using var transport = handler?.Invoke() ?? new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        using var http = new HttpClient(transport) { Timeout = Timeout.InfiniteTimeSpan };

        var model = CreateModel(http, options);

        var context = new WorkspaceContext(chat.Workspace, new ContextManager());

        var runner = new AgentRunner(model, tools, tools, tools.Guard, sessions, context,
            new ChatObserver(sessions, observer));

        var request = new Request(id, objective, options.CreateLimits())
        {
            Conversation = PriorTurns(chat.Messages),
            RequirePlan = true
        };

        State result;

        if (resume)
        {
            result = await runner.ResumeAsync(id, token);
        }
        else
        {
            result = await runner.RunAsync(request, token);
        }

        return result;
    }

    /// <summary>Lists the tools available for the selected project mode.</summary>
    public static IReadOnlyList<Tool> AvailableTools(string folder, Profile access)
    {
        var options = new ChatModelOptions { Access = access };

        var tools = WorkspaceTools(folder, options, null, null).Tools;

        return tools;
    }

    /// <summary>Lists tools using all saved project restrictions.</summary>
    public static IReadOnlyList<Tool> AvailableTools(string folder, ChatModelOptions options)
    {
        var tools = WorkspaceTools(folder, options, null, null).Tools;

        return tools;
    }

    private static Toolbox WorkspaceTools(string folder, ChatModelOptions options, ApprovalGate? gate, string? session, Action<string>? progress = null)
    {
        var skills = new Skills([Path.Combine(folder, ".agents", "skills")]);

        // The picker previews a desktop with a view. A running turn requires a live subscriber.
        var view = gate ?? new ApprovalGate();

        bool interactive = gate == null || view.HasView;

        var policy = new Policy(folder, PermissionsFor(options), interactive ? view.ConfirmAsync : null, skills.Roots);

        var tools = new Toolbox(folder, skills, policy, session: session, enabledTools: options.EnabledTools)
        {
            CommandSeconds = options.CommandMinutes * 60,
            CommandProgress = progress
        };

        return tools;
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

        var profile = new ProviderProfile(options.Provider, options.Provider, options.Endpoint, options.Model);

        if (options.Connection != null)
        {
            var settings = new ProviderSettings(home).Load();

            profile = settings.Providers.SingleOrDefault(p => p.Name == options.Connection)
                ?? throw new ArgumentException("Choose a configured provider in Settings.");

            if (profile.Provider != options.Provider || profile.Endpoint != options.Endpoint)
            {
                throw new ArgumentException("The provider address changed. Select the connection again.");
            }
        }

        var caps = new Capabilities(options.Model, Window: options.Window);

        string? key = profile.ReadKey();

        if (options.CanUseOpenAiKey && options.Connection == null)
        {
            key = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        }

        string level = options.SelectedEffort;

        bool enabled = level is not ("off" or "none" or "automatic");

        string? effort = level switch
        {
            "automatic" when profile.Provider == "ollama" => "automatic",
            "on" or "off" or "automatic" => null,
            _ => level
        };

        IModelProvider model = profile.Provider switch
        {
            "ollama" => new HttpModel(http, caps, profile.Address(), true, key, enabled, effort)
            {
                OnThinking = OnThinking
            },
            "openai" when options.CanUseOpenAiKey => new OpenAiResponsesModel(http, caps, profile.Address(), key, enabled, effort),
            "anthropic" => new AnthropicModel(http, caps, profile.Address(), key),
            _ when ProviderCatalog.Presets.Any(p => p.Provider == profile.Provider) => new HttpModel(http, caps, profile.Address(), false, key, enabled, effort),
            _ => throw new ArgumentException("Unknown model provider.")
        };

        return model;
    }
}
