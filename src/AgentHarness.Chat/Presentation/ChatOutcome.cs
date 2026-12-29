using AgentHarness.Chat.Models;
using AgentHarness.Core.Application;
using AgentHarness.Core.Domain;

namespace AgentHarness.Chat.Presentation;

/// <summary>Separates verified runtime outcomes from assistant assertions.</summary>
public static class ChatOutcome
{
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
        if (Wire.ParseCall(message.Text) != null)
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

        return text;
    }

    internal static string Finish(string status, string answer, IReadOnlyList<ChatActivity> events)
    {
        bool final = status is "Completed" or "PlanBlocked";

        if (final && Wire.ParseCall(answer) == null)
        {
            return answer;
        }

        string reason = status switch
        {
            "RepeatedAction" => "Stopped a repeated action.",
            "Cancelled" => "Cancelled.",
            "TimeLimit" => "The run timed out.",
            _ => "Run stopped. " + status
        };

        var saved = events.LastOrDefault(a => a.Kind == "tool_result" && a.Detail.StartsWith("Saved "));

        var error = events.LastOrDefault(a => a.Kind == "tool_error");

        string summary = string.Join("\n\n", new[] { reason, saved?.Detail, error?.Detail }.Where(x => x != null));

        return summary;
    }
}
