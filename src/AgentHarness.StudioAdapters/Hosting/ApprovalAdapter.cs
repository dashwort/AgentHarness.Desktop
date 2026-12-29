using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.Protocol;

namespace AgentHarness.StudioAdapters.Hosting;

internal sealed class ApprovalAdapter(ApprovalGate gate)
{
    internal async ValueTask<bool> ConfirmAsync(Call call, CancellationToken token)
    {
        if (!call.Valid())
        {
            return false;
        }

        string? command = null;

        if (call.Name == BuiltinToolNames.RunCommand)
        {
            command = CommandPreview.Describe(call);
        }

        var approved = await gate.ConfirmAsync(call, token, command, FileChange(call));

        return approved;
    }

    private static ChatDiff? FileChange(Call call)
    {
        var path = call.Get("path");

        var content = call.Get("content") ?? call.Get("new");

        if (path == null || content == null)
        {
            return null;
        }

        var change = new ChatDiff(path, call.Get("old") ?? "", content);

        return change;
    }
}
