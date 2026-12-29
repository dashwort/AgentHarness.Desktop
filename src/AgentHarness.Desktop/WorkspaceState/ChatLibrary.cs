using AgentHarness.Chat.Models;
using AgentHarness.Chat.Persistence;
using AgentHarness.Desktop.Services;

namespace AgentHarness.Desktop.WorkspaceState;

internal sealed class ChatLibrary(string folder)
{
    private readonly ChatStore _store = new(folder);

    private readonly Dictionary<string, ChatConversation> _chats = [];

    private readonly SemaphoreSlim _writes = new(1, 1);

    internal IEnumerable<ChatConversation> All => _chats.Values.OrderByDescending(chat => chat.Updated);

    internal IReadOnlyList<string> Warnings => _store.Warnings;

    internal ChatConversation Get(string id)
    {
        var chat = _chats[id];

        return chat;
    }

    internal void Put(ChatConversation chat)
    {
        _chats[chat.Id] = chat;
    }

    internal async Task LoadAsync(string workspace)
    {
        var saved = await _store.ListAsync();

        foreach (var chat in saved)
        {
            Put(chat.RecoverInterrupted());
        }
    }

    internal async Task SaveAsync(string id)
    {
        await _writes.WaitAsync();

        try
        {
            var before = Get(id);

            var saved = await Task.Run(() => _store.SaveAsync(before));

            var current = Get(id);

            if (ReferenceEquals(before, current))
            {
                Put(saved);
            }
            else
            {
                Put(current with
                {
                    Revision = saved.Revision,
                    Updated = saved.Updated
                });
            }
        }
        finally
        {
            _writes.Release();
        }
    }

    internal async Task DeleteAsync(string id)
    {
        await _writes.WaitAsync();

        try
        {
            var chat = Get(id);

            await Task.Run(() => _store.DeleteAsync(chat));

            _chats.Remove(id);
        }
        finally
        {
            _writes.Release();
        }
    }
}
