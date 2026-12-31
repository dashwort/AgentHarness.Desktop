using AgentHarness.Workspace.Services;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Chat.ConversationState;
using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Workspace.Controllers;

internal sealed class ChatExecution : IExecutionObserver, IDisposable
{
    private readonly ChatEventBuffer _events = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly ApprovalGate _gate = new();
    private readonly Func<Action, bool> _dispatcher;
    private readonly Action _changed;
    private readonly IProviderDirectory _providers;

    private readonly IChatSession _host;
    private readonly System.Diagnostics.Stopwatch _clock = new();

    private volatile string _commandOutput = "";

    private int _lastSecond;

    private State? _result;

    private string? _answer;

    private bool _done;
    private long? _sessionRevision;
    private string? _pendingOperationId;
    private string? _sessionId;
    private bool _resume;

    internal string LiveStatus
    {
        get
        {
            if (IsStopping)
            {
                return "Stopping…";
            }

            string status = Approval == null ? "Generating" : "Awaiting approval";

            return status;
        }
    }

    internal bool ModelFailed => _result?.Stop == Reason.ModelError;

    internal bool IsStopping
    {
        get; private set;
    }

    internal ChatModelOptions? RunOptions
    {
        get; private set;
    }

    internal ChatRunState State { get; } = new();
    internal PendingApproval? Approval
    {
        get; private set;
    }

    internal ChatExecution(IChatRuntime runtime, Func<Action, bool> dispatcher, Action changed,
        IProviderDirectory providers)
    {
        _providers = providers;

        _dispatcher = dispatcher;

        _changed = changed;

        _host = runtime.Create(_gate, output => _commandOutput = output,
            (part, token) => _events.PublishAsync(new("live", "ollama_thinking", part), token));

        _gate.Requested += RequestApproval;
    }

    public async ValueTask ObserveAsync(Event item, CancellationToken token)
    {
        try
        {
            await _events.PublishAsync(item, _cancel.Token);
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
        {
            return;
        }
    }

    internal async Task<string> StartAsync(ChatConversation chat, ChatMessage objective, string sessionId, bool resume)
    {
        RunOptions = chat.Options;

        _sessionId = sessionId;

        _resume = resume;

        if (resume && chat.Messages.LastOrDefault(item => item.SessionId == sessionId) is { } prior)
        {
            _sessionRevision = prior.SessionRevision;

            _pendingOperationId = prior.PendingOperationId;

            State.Restore(prior);
        }

        _clock.Start();

        var status = await Task.Run(() => Run(chat, objective));

        var final = Complete(status);

        return final;
    }

    internal void Cancel()
    {
        if (_done)
        {
            return;
        }

        IsStopping = true;

        _cancel.Cancel();

        Approval?.TryResolve(false);
    }

    internal void Drain()
    {
        int second = (int)_clock.Elapsed.TotalSeconds;

        bool changed = second != _lastSecond;

        _lastSecond = second;

        while (_events.TryRead(out var item))
        {
            State.Apply(item);

            changed = true;
        }

        if (Approval?.Decision.IsCompleted == true)
        {
            Approval = null;

            changed = true;
        }

        if (changed)
        {
            _changed();
        }
    }

    internal ChatMessage Snapshot(string status)
    {
        var message = new ChatMessage(ChatRole.Assistant, _answer ?? State.Text)
        {
            ElapsedSeconds = (int)_clock.Elapsed.TotalSeconds,
            CommandOutput = _commandOutput,
            OllamaThinking = State.OllamaThinking,
            Summary = State.Summary,
            Context = State.Context,
            Metrics = State.Metrics,
            ReportedInput = State.ReportedInput,
            ReportedOutput = State.ReportedOutput,
            Activities = [.. State.Activities],
            Evidence = TurnEvidence.From(_result),
            Plan = State.Plan,
            SessionId = _sessionId,
            SessionRevision = _sessionRevision,
            PendingOperationId = _pendingOperationId,
            CanResume = _result?.CanResume ?? false,
            RequiresWorkspaceReview = _result?.RequiresWorkspaceReview ?? true,
            Status = status
        };

        return message;
    }

    private void RequestApproval(PendingApproval pending)
    {
        bool queued = _dispatcher(() =>
        {
            if (_cancel.IsCancellationRequested)
            {
                pending.TryResolve(false);

                return;
            }

            Approval = pending;

            _changed();
        });

        if (!queued)
        {
            pending.TryResolve(false);
        }
    }

    private async Task<string> Run(ChatConversation chat, ChatMessage objective)
    {
        string status;

        try
        {
            var result = await _host.RunSessionAsync(chat, objective, chat.Options, this, _sessionId!, _resume, _cancel.Token);

            status = ChatOutcome.Status(result);

            _result = result;

            if (result.Stop == Reason.ModelError)
            {
                status = "Failed · Model request failed";
            }

            if (result.Stop == Reason.ConfigurationChanged)
            {
                status = "Permissions or model changed · start a new session";
            }

            if (result.Pending != null)
            {
                status = ChatOutcome.PendingStatus(result.Stop);
            }
        }
        catch (Exception error)
        {
            _result = _host.InterruptedState;

            status = "Failed · " + _providers.Describe(error, chat.Options.Provider);

            if (error is OperationCanceledException)
            {
                status = "Cancelled";
            }
        }

        return status;
    }

    private string Complete(string status)
    {
        _clock.Stop();

        _done = true;

        Drain();

        if (State.ModelError != null && status == "Failed · Model request failed")
        {
            status = "Failed · " + State.ModelError;
        }

        Approval?.TryResolve(false);

        if (_result != null)
        {
            _sessionRevision = _result.Revision;

            _pendingOperationId = _result.PendingOperation?.Id;
        }

        _answer = State.FinishText(status, _result);

        return status;
    }

    public void Dispose()
    {
        _result = null;

        _gate.Requested -= RequestApproval;

        _cancel.Dispose();
    }
}
