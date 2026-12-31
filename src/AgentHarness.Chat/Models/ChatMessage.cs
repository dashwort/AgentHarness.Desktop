using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;

namespace AgentHarness.Chat.Models;

/// <summary>A message in a conversation.</summary>
public record ChatMessage(ChatRole Role, string Text, string[]? Files = null)
{
    internal const string Interrupted = "Interrupted · inspect workspace before retrying";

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
    internal string? CommandOutput
    {
        get; init;
    }

    /// <summary>Gets transient Ollama display output for this open conversation.</summary>
    internal string? OllamaThinking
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

    /// <summary>Gets the evidence summary saved with a finished reply.</summary>
    public TurnEvidence? Evidence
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

    /// <summary>Gets whether a retry requires reviewing possible side effects.</summary>
    public bool RequiresWorkspaceReview
    {
        get; init;
    }

    /// <summary>Gets the runtime's decision on explicit continuation of this session.</summary>
    public bool CanResume
    {
        get; init;
    }

    /// <summary>Gets the inspected session revision, distinct from the conversation's storage revision.</summary>
    public long? SessionRevision
    {
        get; init;
    }

    /// <summary>Gets the unresolved runtime operation, if any.</summary>
    public string? PendingOperationId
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
