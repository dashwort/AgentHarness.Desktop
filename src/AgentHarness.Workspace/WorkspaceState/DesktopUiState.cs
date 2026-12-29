using AgentHarness.Workspace.Services;
using AgentHarness.Chat.ConversationState;

namespace AgentHarness.Workspace.WorkspaceState;

internal sealed class DesktopUiState(IChatUiStateStore store)
{
    private readonly object _gate = new();
    private int _written = -1;

    internal ChatUiState? Load()
    {
        var state = store.Load();

        return state;
    }

    internal void Save(int revision, ChatUiState state)
    {
        lock (_gate)
        {
            if (revision <= _written)
            {
                return;
            }

            store.Save(state);

            _written = revision;
        }
    }
}
