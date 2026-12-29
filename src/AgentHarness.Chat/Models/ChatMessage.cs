using AgentHarness.Chat.Presentation;
using AgentHarness.Core.Domain;

namespace AgentHarness.Chat.Models;

/// <summary>A message in a conversation.</summary>
public record ChatMessage(ChatRole Role, string Text, string[]? Files = null)
{
    /// <summary>Gets the time spent executing this turn, when recorded.</summary>
    public int? ElapsedSeconds
    {
        get; init;
    }

    /// <summary>Gets the model that produced this reply.</summary>
    public string? ModelLabel
    {
        get; init;
    }

    /// <summary>Gets the original bounded text of selected attachments.</summary>
    public string? AttachmentContent
    {
        get;
        init;
    }

    /// <summary>Combines the message and its saved attachment snapshot.</summary>
    public string ToPrompt()
    {
        string result = Text + AttachmentContent;

        return result;
    }

    /// <summary>Gets the time the message was created.</summary>
    public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Live shell output, excluded from saved conversations.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CommandOutput
    {
        get; init;
    }

    /// <summary>Gets transient Ollama display output for this open conversation.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? OllamaThinking
    {
        get; init;
    }

    /// <summary>Gets a provider supplied reasoning summary, when available.</summary>
    public string? Summary
    {
        get; init;
    }

    /// <summary>Gets the context estimate at the latest model request.</summary>
    public ContextUsage? Context
    {
        get; init;
    }

    /// <summary>Gets cumulative runtime metrics.</summary>
    public Metrics? Metrics
    {
        get; init;
    }

    /// <summary>Gets the last reported input count.</summary>
    public int? ReportedInput
    {
        get; init;
    }

    /// <summary>Gets the last reported output count.</summary>
    public int? ReportedOutput
    {
        get; init;
    }

    /// <summary>Gets the recorded execution activity.</summary>
    public ChatActivity[] Activities { get; init; } = [];

    /// <summary>Gets the proposed change, when available.</summary>
    public ChatDiff? Diff
    {
        get; init;
    }

    /// <summary>Gets the final stop reason.</summary>
    public string? Status
    {
        get; init;
    }

    /// <summary>Gets the task plan for this response.</summary>
    public TaskPlan? Plan
    {
        get; init;
    }

    /// <summary>Gets the private session used to resume this response.</summary>
    public string? SessionId
    {
        get; init;
    }
}
