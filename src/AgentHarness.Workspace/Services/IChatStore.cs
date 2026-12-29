using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.Services;

internal interface IChatStore
{
    IReadOnlyList<string> Warnings
    {
        get;
    }

    Task<ChatConversation[]> ListAsync(CancellationToken token = default);

    Task<ChatConversation> SaveAsync(ChatConversation chat, CancellationToken token = default);

    Task DeleteAsync(ChatConversation chat, CancellationToken token = default);
}
