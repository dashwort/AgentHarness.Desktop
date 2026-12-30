using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class TaskPlanViewModel(WorkspaceViewModel state)
{
    internal Task SetPlanVisibleAsync(bool visible)
    {
        var task = UpdatePlanAsync(options => options with
        {
            PlanVisible = visible
        });

        return task;
    }

    internal Task SetPlanExpandedAsync(bool expanded)
    {
        var task = UpdatePlanAsync(options => options with
        {
            PlanExpanded = expanded
        });

        return task;
    }

    private async Task UpdatePlanAsync(Func<ChatModelOptions, ChatModelOptions> update)
    {
        if (state.Selected == null)
        {
            return;
        }

        var chat = state.Library.Get(state.Selected);

        state.Library.Put(chat with
        {
            Options = update(chat.Options)
        });

        state.UpdateIndicators(state.Library.Get(chat.Id));

        await state.Library.SaveAsync(chat.Id);
    }
}
