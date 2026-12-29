using System.Text;
using AgentHarness.Domain;
using AgentHarness.Chat.Presentation;

namespace AgentHarness.Chat.Models;

/// <summary>Accumulates the visible state of a running chat turn.</summary>
public sealed class ChatRunState
{
    private readonly StringBuilder _text = new();

    private readonly StringBuilder _thinking = new();

    /// <summary>Gets the latest live Ollama display output.</summary>
    public string? OllamaThinking
    {
        get
        {
            if (_thinking.Length == 0)
            {
                return null;
            }

            string thinking = _thinking.ToString();

            return thinking;
        }
    }

    private readonly StringBuilder _summary = new();

    private readonly List<ChatActivity> _activities = [];

    /// <summary>Gets the provider supplied reasoning summary, if available.</summary>
    public string? Summary
    {
        get
        {
            if (_summary.Length == 0)
            {
                return null;
            }

            string summary = _summary.ToString();

            return summary;
        }
    }

    /// <summary>Gets the current response text.</summary>
    public string Text => _text.ToString();

    /// <summary>Gets the final model failure description, if one was reported.</summary>
    public string? ModelError
    {
        get;
        private set;
    }

    /// <summary>Gets the most recent context estimate.</summary>
    public ContextUsage? Context
    {
        get;
        private set;
    }

    /// <summary>Gets cumulative runtime metrics.</summary>
    public Metrics? Metrics
    {
        get;
        private set;
    }

    /// <summary>Gets the latest task plan.</summary>
    public TaskPlan? Plan
    {
        get; private set;
    }

    /// <summary>Gets the last provider input count, if reported.</summary>
    public int? ReportedInput
    {
        get;
        private set;
    }

    /// <summary>Gets the last provider output count, if reported.</summary>
    public int? ReportedOutput
    {
        get;
        private set;
    }

    /// <summary>Gets the visible execution timeline.</summary>
    public IReadOnlyList<ChatActivity> Activities => _activities;

    /// <summary>Applies a runtime event in order.</summary>
    public void Apply(Event item)
    {
        switch (item.Kind)
        {
            case "plan":
                Plan = item.Plan;

                break;
            case "tool":
                _text.Clear();

                goto default;
            case "delta":
                _text.Append(item.Detail);

                break;
            case "ollama_thinking":
                AppendThinking(item.Detail);

                break;
            case "reasoning_summary":
                _summary.Append(item.Detail);

                break;
            case "retry":
                ResetOutput();

                AddActivity(item);

                break;
            case "context":
                Context = item.Context;

                break;
            case "usage":
                ApplyUsage(item);

                break;
            default:
                AddActivity(item);

                break;
        }
    }

    /// <summary>Builds the reply from the final result and verified activity for this turn.</summary>
    public string FinishText(string status, State? state)
    {
        string result = ChatOutcome.Finish(status, state?.Answer ?? "", _activities);

        if (state != null)
        {
            result = ChatOutcome.WithChecks(state, result);
        }

        return result;
    }

    private void ApplyUsage(Event item)
    {
        Metrics = item.Metrics;

        ReportedInput = item.ReportedInput;

        ReportedOutput = item.ReportedOutput;
    }

    private void ResetOutput()
    {
        _thinking.Clear();

        _summary.Clear();

        _text.Clear();
    }

    private void AppendThinking(string detail)
    {
        _thinking.Append(detail);

        const int limit = 32000;

        int excess = _thinking.Length - limit;

        if (excess > 0)
        {
            if (char.IsLowSurrogate(_thinking[excess]))
            {
                excess++;
            }

            _thinking.Remove(0, excess);
        }
    }

    private void AddActivity(Event item)
    {
        if (item.Kind == "model_error")
        {
            ModelError = item.Detail;
        }

        if (_activities.Count >= 500)
        {
            _activities.RemoveAt(0);
        }

        _activities.Add(new(item.Kind, item.Display ?? item.Detail, item.At));
    }
}
