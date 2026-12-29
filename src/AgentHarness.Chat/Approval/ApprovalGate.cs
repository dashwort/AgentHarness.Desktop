using AgentHarness.Domain;
using AgentHarness.Chat.Presentation;

namespace AgentHarness.Chat.Approval;

/// <summary>Bridges runtime permission checks to a user interface.</summary>
public sealed class ApprovalGate
{
    private readonly HashSet<PendingApproval> _open = [];
    private Action<PendingApproval>? _view;

    /// <summary>Raised when a call needs a decision.</summary>
    public event Action<PendingApproval>? Requested
    {
        add
        {
            lock (_open)
            {
                _view += value;
            }
        }
        remove
        {
            lock (_open)
            {
                _view -= value;

                foreach (var pending in _open)
                {
                    pending.TryResolve(false);
                }

                _open.Clear();
            }
        }
    }

    /// <summary>Gets whether a view is listening for decisions.</summary>
    public bool HasView => _view != null;

    /// <summary>Waits for a decision and denies when no view is available or cancellation occurs.</summary>
    public async ValueTask<bool> ConfirmAsync(Call call, CancellationToken token, string? command = null, ChatDiff? diff = null)
    {
        if (call.Name == BuiltinToolNames.RunCommand && string.IsNullOrWhiteSpace(command))
        {
            return false;
        }

        Action<PendingApproval>? handler;

        var pending = new PendingApproval(call, command, diff);

        lock (_open)
        {
            handler = _view;

            if (handler == null || token.IsCancellationRequested)
            {
                return false;
            }

            _open.Add(pending);
        }

        using var registration = token.Register(() => pending.TryResolve(false));

        try
        {
            handler(pending);

            bool approved = await pending.Decision;

            lock (_open)
            {
                bool allowed = _open.Contains(pending) && approved && !token.IsCancellationRequested;

                return allowed;
            }
        }
        finally
        {
            lock (_open)
            {
                _open.Remove(pending);
            }
        }
    }
}
