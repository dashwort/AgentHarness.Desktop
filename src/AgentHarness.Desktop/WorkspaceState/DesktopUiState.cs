using AgentHarness.Chat.Persistence;
using AgentHarness.Chat.ConversationState;

namespace AgentHarness.Desktop.WorkspaceState;

internal sealed class DesktopUiState(string root)
{
    private readonly ChatUiStateStore _store = new(root);
    private readonly object _gate = new();
    private int _written = -1;
    private bool _loadFailed;

    internal bool CanSave => !_loadFailed;

    internal ChatUiState? Load()
    {
        try
        {
            var state = _store.Load();

            return state;
        }
        catch
        {
            _loadFailed = true;

            throw;
        }
    }

    internal void Save(int revision, ChatUiState state)
    {
        lock (_gate)
        {
            if (_loadFailed)
            {
                throw new InvalidDataException("The existing draft state could not be read and has been preserved.");
            }

            if (revision <= _written)
            {
                return;
            }

            _store.Save(state);

            _written = revision;
        }
    }
}
