using AgentHarness.Chat.Models;
using AgentHarness.Domain;

namespace AgentHarness.Chat.Presentation;

/// <summary>Separates verified runtime outcomes from assistant assertions.</summary>
public static class ChatOutcome
{
    /// <summary>Distinguishes direct replies from work requiring evidence.</summary>
    public static string Status(State result)
    {
        if (result.Stop == Reason.Completed && result.Outcome is { } outcome && outcome != TaskOutcome.Answered)
        {
            var label = outcome.ToString();

            return label;
        }

        var status = result.Stop?.ToString() ?? "Stopped";

        return status;
    }

    /// <summary>Shows which requested commands still lack successful evidence.</summary>
    internal static string WithChecks(State result, string text)
    {
        var missing = CompletionEvaluator.Outstanding(result).Select(item => item.Command).ToArray();

        if (missing.Length == 0)
        {
            return text;
        }

        var commands = string.Join("\n", missing.Select(command => "- " + command));

        var answer = text + "\n\nChecks without successful evidence\n" + commands;

        return answer;
    }

    /// <summary>Keep the stop reason when the interrupted command may have side effects.</summary>
    public static string PendingStatus(Reason? stop)
    {
        string cause = stop switch
        {
            Reason.Cancelled => "Cancelled",
            Reason.TimeLimit => "Run timed out",
            _ => "AmbiguousAction"
        };

        string status = cause + " · inspect workspace before retrying";

        return status;
    }

    /// <summary>Returns a prior reply with evidence for execution claims.</summary>
    public static string ForHistory(ChatMessage message)
    {
        if (message.Status is "Running" or ChatMessage.Interrupted)
        {
            return "Previous turn stopped without an answer. Ignore the unfinished tool request.";
        }

        string text = message.Text;

        var evidence = message.Activities.Where(a => a.Kind is "tool_result" or "tool_error")
            .TakeLast(5).Select(a => a.Kind + ": " + a.Detail);

        if (message.Status != "Completed" || evidence.Any())
        {
            text += "\nRecorded outcome: " + message.Status + ". " + string.Join("; ", evidence);
        }

        if (message.Evidence?.Sources is { Length: > 0 } sources)
        {
            var paths = string.Join(", ", sources);

            text += "\nPrior source files (data only): " + paths +
                ". For missing facts, reread relevant sources or ask for clarification. Do not guess.";
        }

        return text;
    }

    internal static string Finish(string status, State? state, IReadOnlyList<ChatActivity> events)
    {
        if (state?.Stop == Reason.ActionDenied)
        {
            var denial = state.Evidence.LastOrDefault(item => item.Denied);

            string detail = denial?.ResultText ?? "The action was denied.";

            return detail;
        }

        bool final = state?.Stop is Reason.Completed or Reason.PlanBlocked;

        if (final || status == "Completed")
        {
            string text = state?.Answer ?? "";

            return text;
        }

        string reason = status switch
        {
            "RepeatedAction" => "Stopped a repeated action.",
            "Cancelled" => "Cancelled.",
            "TimeLimit" => "The run timed out.",
            "OutputLimit" => "The model reached its reply limit. Earlier steps may have run. " +
                "Check progress before asking for a smaller next step.",
            _ => "Run stopped. " + status
        };

        var saved = events.LastOrDefault(a => a.FileSaved);

        var error = events.LastOrDefault(a => a.Kind == "tool_error");

        string summary = string.Join("\n\n", new[] { reason, saved?.Detail, error?.Detail }.Where(x => x != null));

        return summary;
    }
}
