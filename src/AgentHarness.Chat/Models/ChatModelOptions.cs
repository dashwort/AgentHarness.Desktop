using AgentHarness.Adapters.Security;
using AgentHarness.Core.Domain;

namespace AgentHarness.Chat.Models;

/// <summary>Configures a model and the permission level for a chat run.</summary>
public record ChatModelOptions(string Provider = "ollama", string Model = "",
    string Endpoint = "http://localhost:11434", int Window = 32768, bool Think = false, int TokenBudget = 250000)
{
    /// <summary>Maximum minutes for one attached shell command.</summary>
    public int CommandMinutes { get; init; } = 20;

    /// <summary>Maximum minutes for one Studio run.</summary>
    public int RunMinutes { get; init; } = 60;

    /// <summary>Reads the old file review preference during migration.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Interactive")]
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacyInteractive
    {
        get; init;
    }

    /// <summary>Gets the explicit choice for the current model or null for legacy settings.</summary>
    public string? Effort
    {
        get; init;
    }

    /// <summary>Gets the live transcript preference.</summary>
    public ProgressDetail Progress
    {
        get; init;
    } = ProgressDetail.Standard;

    /// <summary>Gets whether the task plan is shown in Studio.</summary>
    public bool PlanVisible { get; init; } = true;

    /// <summary>Gets the effort supported by the selected endpoint and model.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string SelectedEffort => ReasoningLevels.Select(this);

    /// <summary>Gets the project access mode for this run.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(LegacyProfileConverter))]
    public Profile Access
    {
        get; init;
    } = Profile.ReadOnly;

    /// <summary>Gets whether Project may request native commands.</summary>
    public bool CommandsEnabled
    {
        get; init;
    } = true;

    /// <summary>Gets whether file changes require review.</summary>
    public bool ReviewFiles
    {
        get; init;
    }

    /// <summary>Gets enabled tool names, or null to enable all available tools.</summary>
    public string[]? EnabledTools
    {
        get; init;
    }

    /// <summary>Gets the name of the connection, without including credentials in history.</summary>
    public string? Connection
    {
        get; init;
    }

    /// <summary>Identifies a change in the recipient of prior turns.</summary>
    public bool RequiresConfirmation(ChatModelOptions next, bool newAccount)
    {
        bool serviceChanged = Provider != next.Provider || Endpoint != next.Endpoint;

        bool changed = serviceChanged || Connection != next.Connection || newAccount;

        return changed;
    }

    /// <summary>Gets whether the default OpenAI key may be sent to this endpoint.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanUseOpenAiKey
    {
        get
        {
            var uri = Validate();

            bool trustedOrigin = uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
                uri.Host.Equals("api.openai.com", StringComparison.OrdinalIgnoreCase);

            bool allowed = Provider == "openai" && trustedOrigin;

            return allowed;
        }
    }

    /// <summary>Creates the separate context and cumulative run limits.</summary>
    public Limits CreateLimits()
    {
        ValidateLimits();

        var limits = new Limits(Seconds: RunMinutes * 60, Context: Window, Tokens: TokenBudget);

        return limits;
    }

    /// <summary>Validates model settings and returns the endpoint.</summary>
    public Uri Validate()
    {
        ValidateLimits();

        if (string.IsNullOrWhiteSpace(Model))
        {
            throw new ArgumentException("Select a model before sending.");
        }

        if (!Uri.TryCreate(Endpoint, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Enter a valid model endpoint.");
        }

        bool localHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;

        bool safeScheme = uri.Scheme == Uri.UriSchemeHttps || localHttp;

        bool hasSecrets = !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment);

        if (!safeScheme || hasSecrets)
        {
            throw new ArgumentException("Use HTTPS or a loopback HTTP endpoint without credentials or query parameters.");
        }

        return uri;
    }

    private void ValidateLimits()
    {
        bool invalidCommand = CommandMinutes is < 1 or > 1440;

        if (invalidCommand || RunMinutes is < 1 or > 1440)
        {
            throw new ArgumentException("Choose command and run limits between 1 and 1440 minutes.");
        }

        if (Window < 1024 || Window > 2_000_000)
        {
            throw new ArgumentException("Choose a context window from 1024 to 2000000.");
        }

        if (TokenBudget < Window || TokenBudget > 40_000_000)
        {
            throw new ArgumentException("The run token budget must cover the context window and be at most 40000000.");
        }
    }
}
