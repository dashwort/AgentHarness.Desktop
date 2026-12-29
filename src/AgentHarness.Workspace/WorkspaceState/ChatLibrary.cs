using AgentHarness.Workspace.Services;
using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.WorkspaceState;

internal sealed class ChatLibrary(IChatStore store)
{
    private readonly Dictionary<string, ChatConversation> _chats = [];

    private readonly Dictionary<string, string> _saveErrors = [];

    private readonly SemaphoreSlim _writes = new(1, 1);

    internal IEnumerable<ChatConversation> All => _chats.Values.OrderByDescending(chat => chat.Updated);

    internal IReadOnlyList<string> Warnings => store.Warnings;

    internal ChatConversation Get(string id)
    {
        var chat = _chats[id];

        return chat;
    }

    internal void Put(ChatConversation chat)
    {
        _chats[chat.Id] = chat;
    }

    internal async Task LoadAsync()
    {
        var saved = await store.ListAsync();

        foreach (var chat in saved)
        {
            Put(chat.RecoverInterrupted());
        }
    }

    internal string? SaveError(string id)
    {
        var message = _saveErrors.GetValueOrDefault(id);

        return message;
    }

    internal async Task SaveAsync(string id)
    {
        await _writes.WaitAsync();

        try
        {
            var before = Get(id);

            var saved = await Task.Run(() => store.SaveAsync(before));

            _saveErrors.Remove(id);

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
        catch (Exception error)
        {
            _saveErrors[id] = "Save failed · " + error.Message;

            throw;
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

            await Task.Run(() => store.DeleteAsync(chat));

            _chats.Remove(id);

            _saveErrors.Remove(id);
        }
        finally
        {
            _writes.Release();
        }
    }
}
