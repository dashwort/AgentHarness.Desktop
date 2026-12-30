using AgentHarness.Adapters.Models.Providers;
using AgentHarness.StudioAdapters;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.WorkspaceState;
using AgentHarness.Domain;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class TaskProgressTests
{
    [Fact]
    public void DirectDenialExplainsTheSkippedActionWithoutAPlan()
    {
        var state = new State(new("id", "run"), "project", "model", [], [], new(),
            Stop: Reason.ActionDenied, Answer: "All done")
        {
            Evidence = [new(1, "run_command", ToolEffect.Command, "exit 0", ToolResultCode.Denied, null, null, DateTimeOffset.UtcNow)
            {
                Denied = true,
                ResultText = "Approval declined. Command skipped."
            }]
        };

        Assert.Equal("Approval declined. Command skipped.", ChatOutcome.Finish("ActionDenied", state, []));

        Assert.Null(TaskProgress.Create(state.Plan, false, false, false, "ActionDenied"));
    }

    [Theory]
    [InlineData(0, true, null, null)]
    [InlineData(1, true, null, null)]
    [InlineData(1, false, "Missing file", "Blocked")]
    [InlineData(2, false, "Review failed", "Blocked")]
    [InlineData(2, false, null, "OutputLimit")]
    [InlineData(2, false, null, "Completed")]
    public void CommandArgumentsStayOutOfProgress(int cursor, bool running, string? blocker, string? outcome)
    {
        const string command = "run_command build --token private";

        var plan = new TaskPlan(["read_file notes.txt", command], cursor, Blocker: blocker);

        var progress = TaskProgress.Create(plan, running, false, running && cursor == 1, outcome)!;

        Assert.Equal(["read_file notes.txt", "run_command"], progress.Steps.Select(step => step.Title));

        Assert.DoesNotContain("private", progress.Title);

        Assert.DoesNotContain("private", progress.Detail);

        Assert.Equal(command, plan.Items[1]);
    }

    [Fact]
    public async Task CollapsePersistsForOneChatWithoutHidingItsPlan()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var providers = new ProviderDirectory(new ProviderSettings(root.FullName));

            var store = new ChatStore(Path.Combine(root.FullName, "chats"));

            var state = new WorkspaceViewModel(root.FullName, new ChatLibrary(store), providers);

            var chat = ChatConversation.Create("First", root.FullName, "model");

            state.Library.Put(chat);

            state.Selected = chat.Id;

            var plans = new TaskPlanViewModel(state);

            await plans.SetPlanExpandedAsync(false);

            var saved = await store.LoadAsync(chat.Id);

            Assert.False(saved.Options.PlanExpanded);

            Assert.True(saved.Options.PlanVisible);

            Assert.True(ChatConversation.Create("Second", root.FullName, "model").Options.PlanExpanded);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void TimelineAndFocusShareTheSameStep()
    {
        var plan = new TaskPlan(["Inspect", "Build", "Test"], 1);

        var progress = TaskProgress.Create(plan, true, false, false)!;

        Assert.Equal("Build", progress.Title);

        Assert.Equal("Up next · Test", progress.Detail);

        Assert.Equal("1 of 3 complete", progress.Count);

        Assert.Equal(["Done", "Running", "Queued"], progress.Steps.Select(step => step.Status));

        Assert.Null(TaskProgress.Create(null, true, false, false));

        Assert.Null(TaskProgress.Create(new TaskPlan([]), true, false, false));
    }

    [Fact]
    public void BlockerRemainsVisibleBeforeTheFirstStepExists()
    {
        var plan = new TaskPlan([], Blocker: "Missing workspace");

        var progress = TaskProgress.Create(plan, false, false, false)!;

        Assert.Empty(progress.Steps);

        Assert.Equal("Blocked", progress.Status);

        Assert.Equal("Missing workspace", progress.Detail);

        Assert.False(progress.Finished);
    }

    [Theory]
    [InlineData(false, false, false, null, "Paused")]
    [InlineData(true, true, false, null, "Stopping")]
    [InlineData(true, false, true, null, "Waiting for approval")]
    [InlineData(true, false, false, "Missing file", "Blocked")]
    [InlineData(false, false, false, "Missing file", "Blocked")]
    public void InactiveStepsNeverSpin(bool running, bool stopping, bool approval, string? blocker, string expected)
    {
        var plan = new TaskPlan(["Inspect"], Blocker: blocker);

        var progress = TaskProgress.Create(plan, running, stopping, approval)!;

        Assert.Equal(expected, progress.Status);

        Assert.Equal(expected, progress.Steps[0].Status);

        Assert.False(progress.Steps[0].Active);

        if (blocker != null)
        {
            Assert.Equal(blocker, progress.Detail);
        }
    }

    [Theory]
    [InlineData(0, "Run stopped", "Queued")]
    [InlineData(1, "Done", "Run stopped")]
    [InlineData(2, "Marked done", "Marked done")]
    public void OutputLimitStopsAtTheRecordedCursor(int cursor, string first, string second)
    {
        var plan = new TaskPlan(["Read", "Build"], cursor);

        var progress = TaskProgress.Create(plan, false, false, false, "OutputLimit")!;

        Assert.Equal("Run stopped", progress.Status);

        Assert.Equal(cursor, progress.Completed);

        Assert.Equal([first, second], progress.Steps.Select(step => step.Status));

        Assert.Contains("Run stopped", progress.Position);

        Assert.DoesNotContain("All steps complete", progress.Title);

        Assert.DoesNotContain("Up next", progress.Detail);

        Assert.All(progress.Steps, step => Assert.False(step.Active));
    }

    [Theory]
    [InlineData("Cancelled", "Cancelled")]
    [InlineData("Cancelled · inspect workspace before retrying", "Cancelled")]
    [InlineData("RepeatedAction", "Run stopped")]
    [InlineData("PlanBlocked", "Blocked")]
    [InlineData("ActionDenied", "Blocked")]
    [InlineData("Paused", "Paused")]
    public void UnfinishedPlansShowWhyWorkStopped(string outcome, string expected)
    {
        var plan = new TaskPlan(["Read", "Build"], 1);

        var progress = TaskProgress.Create(plan, false, false, false, outcome)!;

        Assert.Equal(expected, progress.Status);

        Assert.Equal(["Done", expected], progress.Steps.Select(step => step.Status));
    }

    [Theory]
    [InlineData(true, false, false, "Running")]
    [InlineData(true, false, true, "Waiting for approval")]
    [InlineData(true, true, false, "Stopping")]
    public void LiveProgressTakesPrecedenceOverAnEarlierStop(bool running, bool stopping, bool approval, string expected)
    {
        var plan = new TaskPlan(["Read", "Build"], 1);

        var progress = TaskProgress.Create(plan, running, stopping, approval, "OutputLimit")!;

        Assert.Equal(expected, progress.Status);
    }

    [Fact]
    public void DirectAnswersLeaveNoTaskPanel()
    {
        Assert.Null(TaskProgress.Create(null, false, false, false, "Completed"));

        Assert.Null(TaskProgress.Create(new TaskPlan([]), false, false, false, "Completed"));
    }

    [Theory]
    [InlineData("RepeatedAction", "Run stopped")]
    [InlineData("Unverified", "Unverified")]
    [InlineData("Cancelled", "Cancelled")]
    public void FullChecklistDoesNotHideAnUnsuccessfulOutcome(string outcome, string expected)
    {
        var plan = new TaskPlan(["Read files", "Report counts"], 2);

        var progress = TaskProgress.Create(plan, false, false, false, outcome)!;

        Assert.Equal(expected, progress.Status);

        Assert.Equal("2 of 2 marked done", progress.Count);

        Assert.NotEqual("All steps complete", progress.Title);

        Assert.All(progress.Steps, step => Assert.Equal("Marked done", step.Status));

        Assert.Equal("Reviewing", TaskProgress.Create(plan, true, false, false, "Generating")!.Status);

        Assert.Equal("Steps complete", TaskProgress.Create(plan, false, false, false, "Completed")!.Status);
    }

    [Theory]
    [InlineData("Verified")]
    [InlineData("Completed")]
    public void SuccessfulRunsKeepTheirCompletedSteps(string outcome)
    {
        var progress = TaskProgress.Create(new TaskPlan(["Check"], 1), false, false, false, outcome)!;

        Assert.Equal("Steps complete", progress.Status);

        Assert.Equal("Done", Assert.Single(progress.Steps).Status);
    }

    [Fact]
    public void FinishingStepsIsDistinctFromFinishingReview()
    {
        var plan = new TaskPlan(["Build"], 1);

        var review = TaskProgress.Create(plan, true, false, false)!;

        Assert.Equal("Reviewing", review.Status);

        Assert.Equal("Done", review.Steps[0].Status);

        Assert.Equal("Steps complete", TaskProgress.Create(plan, false, false, false)!.Status);

        var blocked = plan with
        {
            Blocker = "Review failed"
        };

        var result = TaskProgress.Create(blocked, false, false, false)!;

        Assert.Equal("Review failed", result.Detail);

        Assert.Equal("Blocked", result.Status);

        Assert.Equal("1 of 1 marked done", result.Count);

        Assert.NotEqual("All steps complete", result.Title);
    }
}
