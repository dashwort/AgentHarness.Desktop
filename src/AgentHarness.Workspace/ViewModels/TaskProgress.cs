using AgentHarness.Domain;

namespace AgentHarness.Workspace.ViewModels;

internal sealed record TaskProgress(TaskStep[] Steps, int Completed, string Status, string Title, string Detail)
{
    internal bool Unconfirmed => Status is "Run stopped" or "Cancelled" or "Unverified";

    private bool Marked => Unconfirmed || ReviewBlocked;

    private bool ReviewBlocked => Finished && Status == "Blocked";

    private string CountLabel => Marked ? "marked done" : "complete";

    internal string Count => $"{Completed} of {Steps.Length} {CountLabel}";

    internal bool Finished => Steps.Length > 0 && Completed == Steps.Length;

    internal string Position => Finished ? Status : Current;

    private string Current => $"Step {Completed + 1} of {Steps.Length} · {Status}";

    internal static TaskProgress? Create(TaskPlan? plan, bool running, bool stopping, bool approval, string? outcome = null)
    {
        if (plan?.Items is not { Length: > 0 })
        {
            var pending = BeforeSteps(plan);

            return pending;
        }

        var items = plan.Items.Select(DisplayStep).ToArray();

        int cursor = Math.Clamp(plan.Cursor, 0, items.Length);

        bool finished = cursor == items.Length;

        string status = Describe(plan, running, stopping, approval, finished, outcome);

        if (finished && status == "Blocked")
        {
            var blocked = Unsuccessful(items, status, plan.Blocker ?? "");

            return blocked;
        }

        bool success = outcome is "Completed" or "Verified";

        if (status == "Steps complete" && outcome != null && !success)
        {
            var stopped = Unsuccessful(items, InactiveStatus(outcome));

            return stopped;
        }

        var steps = BuildSteps(items, cursor, status);

        string title = "All steps complete";

        if (!finished)
        {
            title = items[cursor];
        }

        string detail = DetailFor(plan.Blocker, items, cursor, status);

        var progress = new TaskProgress(steps, cursor, status, title, detail);

        return progress;
    }

    private static string InactiveStatus(string? outcome)
    {
        string status = outcome switch
        {
            null or "Paused" => "Paused",
            "Unverified" => "Unverified",
            _ when outcome.StartsWith("Cancelled", StringComparison.Ordinal) => "Cancelled",
            "Blocked" or "PlanBlocked" or "ActionDenied" => "Blocked",
            _ => "Run stopped"
        };

        return status;
    }

    private static TaskProgress Unsuccessful(string[] items, string status, string detail = "")
    {
        var steps = items.Select(item => new TaskStep(item, "Marked done")).ToArray();

        string title = status == "Blocked" ? "Review blocked" : "Check the result in chat";

        var progress = new TaskProgress(steps, items.Length, status, title, detail);

        return progress;
    }

    private static TaskStep[] BuildSteps(string[] items, int cursor, string status)
    {
        var steps = new TaskStep[items.Length];

        for (int index = 0; index < items.Length; index++)
        {
            string label = index.CompareTo(cursor) switch
            {
                < 0 => "Done",
                0 => status,
                _ => "Queued"
            };

            steps[index] = new(items[index], label);
        }

        return steps;
    }

    private static TaskProgress? BeforeSteps(TaskPlan? plan)
    {
        if (string.IsNullOrWhiteSpace(plan?.Blocker))
        {
            return null;
        }

        var blocked = new TaskProgress([], 0, "Blocked", "Task plan", plan.Blocker);

        return blocked;
    }

    private static string DisplayStep(string step)
    {
        if (step.StartsWith(BuiltinToolNames.RunCommand + " ", StringComparison.Ordinal))
        {
            return BuiltinToolNames.RunCommand;
        }

        return step;
    }

    private static string DetailFor(string? blocker, string[] items, int cursor, string status)
    {
        if (!string.IsNullOrWhiteSpace(blocker))
        {
            return blocker;
        }

        if (status is "Run stopped" or "Cancelled" or "Blocked")
        {
            return "";
        }

        if (cursor + 1 < items.Length)
        {
            string next = "Up next · " + items[cursor + 1];

            return next;
        }

        return "";
    }

    private static string Describe(TaskPlan plan, bool running, bool stopping, bool approval, bool finished, string? outcome)
    {
        if (!string.IsNullOrWhiteSpace(plan.Blocker))
        {
            return "Blocked";
        }

        if (stopping)
        {
            return "Stopping";
        }

        if (approval)
        {
            return "Waiting for approval";
        }

        if (finished)
        {
            string review = running ? "Reviewing" : "Steps complete";

            return review;
        }

        if (running)
        {
            return "Running";
        }

        string status = InactiveStatus(outcome);

        return status;
    }
}
