using AgentHarness.Chat.Models;

namespace AgentHarness.Chat.Presentation;

/// <summary>Formats the public events of a single assistant turn.</summary>
public static class ChatProgress
{
    internal static string Inspection(ChatMessage message)
    {
        if (message.SessionId == null || message.SessionRevision == null)
        {
            return "";
        }

        var text = $"Session {message.SessionId} · revision {message.SessionRevision}";

        if (message.PendingOperationId != null)
        {
            text += "\nPending operation " + message.PendingOperationId;
        }

        return text;
    }

    internal static bool NeedsRetryReview(ChatMessage message)
    {
        bool review = message.RequiresWorkspaceReview || message.PendingOperationId != null;

        return review;
    }

    internal static bool NeedsResumeReview(ChatMessage message)
    {
        bool inspected = message.Evidence?.CanResumeWithoutReview == true;

        bool confirmed = inspected && message.SessionRevision != null && message.CanResume;

        bool review = NeedsRetryReview(message) || !confirmed;

        return review;
    }

    internal static bool CanResume(ChatConversation chat, int index)
    {
        bool latest = index > 0 && index == chat.Messages.Length - 1;

        if (!latest || chat.Messages[index - 1].Role != ChatRole.User)
        {
            return false;
        }

        var reply = chat.Messages[index];

        bool allowed = reply.Role == ChatRole.Assistant && CanResume(reply);

        return allowed;
    }

    internal static bool CanResume(ChatMessage message)
    {
        bool stopped = message.CanResume || message.Status == ChatMessage.Interrupted;

        bool hasSession = message.SessionId != null && message.PendingOperationId == null;

        bool resumable = stopped && message.Status != "Running" && hasSession;

        return resumable;
    }

    /// <summary>Describes the latest action and running time.</summary>
    public static string Live(ChatMessage message)
    {
        var latest = message.Activities.LastOrDefault();

        string action = Describe(latest);

        if (message.Status is "Awaiting approval" or "Stopping…")
        {
            action = message.Status;
        }
        else if (latest?.Kind == "model" && message.Text.Length > 0)
        {
            action = "Writing response";
        }

        string label = action + " · " + Duration(message);

        return label;
    }

    /// <summary>Summarizes the outcome without hiding failure or cancellation.</summary>
    public static string Finished(ChatMessage message)
    {
        string outcome = message.Status switch
        {
            null or "Completed" => "Worked",
            "ModelError" => "Failed",
            "RepeatedAction" => "Stopped repeated action",
            _ => message.Status.Split('·')[0].Trim()
        };

        if (message.Status == "Unverified" && message.Evidence?.NoChecks == true)
        {
            outcome = "Unverified · no independent check configured";
        }

        int count = message.Activities.Count(IsActivityEvent);

        string events = count switch
        {
            0 => "",
            1 => " · 1 event",
            _ => $" · {count} events"
        };

        if (message.ElapsedSeconds == null)
        {
            string shortLabel = outcome + events;

            return shortLabel;
        }

        string label = outcome + " after " + Duration(message) + events;

        if (outcome == "Worked")
        {
            label = outcome + " for " + Duration(message) + events;
        }

        return label;
    }

    private static string Duration(ChatMessage message)
    {
        int seconds = message.ElapsedSeconds ?? 0;

        string duration = $"{seconds}s";

        if (seconds >= 60)
        {
            duration = $"{seconds / 60}m {seconds % 60}s";
        }

        return duration;
    }

    private static bool IsActivityEvent(ChatActivity item)
    {
        bool live = item.Kind is "model" or "tool" or "retry";

        bool step = item.OperationId != null || live;

        return step;
    }

    /// <summary>Combines the bounded activity log with provider supplied summaries.</summary>
    public static string Details(ChatMessage message)
    {
        var lines = message.Activities.Where(a => a.Kind is not ("started" or "finished")).Select(Describe);

        string details = string.Join("\n", lines);

        if (!string.IsNullOrWhiteSpace(message.OllamaThinking))
        {
            details = (details + "\n\n" + message.OllamaThinking).Trim();
        }

        if (!string.IsNullOrWhiteSpace(message.Summary))
        {
            details = (details + "\n\n" + message.Summary).Trim();
        }

        if (!string.IsNullOrWhiteSpace(message.CommandOutput))
        {
            details = (details + "\n\n" + message.CommandOutput).Trim();
        }

        if (message.Status == "Unverified" && message.Evidence is { NoChecks: true } evidence)
        {
            string read = evidence.Readbacks switch
            {
                0 => "",
                1 => " Studio reread 1 file after saving it.",
                _ => $" Studio reread {evidence.Readbacks} files after saving them."
            };

            details = $"Run completed.{read} No independent check was configured.\n" + details;
        }

        return details;
    }

    private static string Describe(ChatActivity? activity)
    {
        string action = activity?.Kind switch
        {
            null or "started" => "Starting",
            "model" => "Thinking",
            "tool" => "Running " + activity.Detail,
            "tool_result" when activity.Detail.Contains(' ') => activity.Detail,
            "tool_error" when activity.Detail.Contains(' ') => activity.Detail,
            "tool_result" => "Finished " + activity.Detail,
            "tool_error" => "Failed to run " + activity.Detail,
            "model_error" => "Model request failed",
            "retry" => "Retrying request",
            "finished" => activity.Detail,
            _ => (activity.Kind + " " + activity.Detail).Trim()
        };

        return action;
    }
}
