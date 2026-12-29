using AgentHarness.Domain;
using AgentHarness.Chat.Presentation;

namespace AgentHarness.Chat.Approval;

/// <summary>A single permission decision waiting for the user.</summary>
public sealed class PendingApproval(Call call, string? command, ChatDiff? diff)
{
    private readonly TaskCompletionSource<bool> _decision = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Gets the exact call being reviewed.</summary>
    public Call Call => call;

    /// <summary>Gets the exact command and shell for review.</summary>
    public string? Command => command;

    /// <summary>Gets the proposed file change for review.</summary>
    public ChatDiff? Diff => diff;

    /// <summary>Gets the decision task.</summary>
    public Task<bool> Decision => _decision.Task;

    /// <summary>Resolves the request once.</summary>
    public bool TryResolve(bool approved)
    {
        var resolved = _decision.TrySetResult(approved);

        return resolved;
    }
}
