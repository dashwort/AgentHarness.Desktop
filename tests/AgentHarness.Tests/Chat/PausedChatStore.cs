using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests.Chat;

internal sealed class PausedChatStore : IChatStore
{
    internal TaskCompletionSource Saving { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal ChatConversation? Saved
    {
        get; private set;
    }

    internal bool FailFinalSave
    {
        get; init;
    }

    public IReadOnlyList<string> Warnings => [];

    public Task<ChatConversation[]> ListAsync(CancellationToken token = default)
    {
        throw new NotSupportedException();
    }

    public async Task<ChatConversation> SaveAsync(ChatConversation chat, CancellationToken token = default)
    {
        Saving.TrySetResult();

        await Continue.Task.WaitAsync(TimeSpan.FromSeconds(10), token);

        if (FailFinalSave && Saved != null)
        {
            throw new IOException("Disk full");
        }

        Saved = chat with
        {
            Revision = chat.Revision + 1
        };

        return Saved;
    }

    public Task DeleteAsync(ChatConversation chat, CancellationToken token = default)
    {
        throw new NotSupportedException();
    }
}
