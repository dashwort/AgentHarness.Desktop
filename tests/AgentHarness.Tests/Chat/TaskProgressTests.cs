using AgentHarness.Adapters.Models.Providers;
using AgentHarness.StudioAdapters;
using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Workspace.WorkspaceState;
using AgentHarness.Domain;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class TaskProgressTests
{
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
