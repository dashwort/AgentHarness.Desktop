using AgentHarness.Adapters.Models.Providers;
using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Hosting;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Chat.ConversationState;
using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;
using Microsoft.UI.Dispatching;

namespace AgentHarness.Desktop.Controllers;

internal sealed class ChatExecution : IExecutionObserver
{
    private readonly ChatEventBuffer _events = new();
    private readonly CancellationTokenSource _cancel = new();
    private readonly ApprovalGate _gate = new();
    private readonly DispatcherQueue _dispatcher;
    private readonly Action _changed;
    private readonly Action<ChatExecution, string> _finished;
    private readonly ChatAgentHost _host;
    private readonly System.Diagnostics.Stopwatch _clock = new();

    private volatile string _commandOutput = "";

    private int _lastSecond;

    private string _finalAnswer = "";

    private string? _answer;

    private bool _done;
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

    internal ChatExecution(string home, DispatcherQueue dispatcher, Action changed,
        Action<ChatExecution, string> finished)
    {
        _dispatcher = dispatcher;

        _changed = changed;

        _finished = finished;

        _host = new(home, _gate)
        {
            OnCommandOutput = output => _commandOutput = output,
            OnThinking = (part, token) => _events.PublishAsync(new("live", "ollama_thinking", part), token)
        };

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

    internal void Start(ChatConversation chat, string objective, string sessionId, bool resume)
    {
        RunOptions = chat.Options;

        _sessionId = sessionId;

        _resume = resume;

        _clock.Start();

        _ = Task.Run(() => Run(chat, objective));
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
            Plan = State.Plan,
            SessionId = _sessionId,
            Status = status
        };

        return message;
    }

    private void RequestApproval(PendingApproval pending)
    {
        bool queued = _dispatcher.TryEnqueue(() =>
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

    private async Task Run(ChatConversation chat, string objective)
    {
        string status;

        try
        {
            var result = await _host.RunSessionAsync(chat, objective, chat.Options, this, _sessionId!, _resume, _cancel.Token);

            status = result.Stop?.ToString() ?? "Stopped";

            _finalAnswer = result.Answer;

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
            status = "Failed · " + ProviderNotice.Describe(error, chat.Options.Provider);

            if (error is OperationCanceledException)
            {
                status = "Cancelled";
            }
        }

        _dispatcher.TryEnqueue(() => Complete(status));
    }

    private void Complete(string status)
    {
        _clock.Stop();

        _done = true;

        Drain();

        if (State.ModelError != null && status == "Failed · Model request failed")
        {
            status = "Failed · " + State.ModelError;
        }

        Approval?.TryResolve(false);

        _answer = State.FinishText(status, _finalAnswer);

        _finished(this, status);

        _cancel.Dispose();
    }
}
