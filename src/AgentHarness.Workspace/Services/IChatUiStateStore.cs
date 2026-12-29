using AgentHarness.Chat.ConversationState;

namespace AgentHarness.Workspace.Services;

internal interface IChatUiStateStore
{
    ChatUiState? Load();

    void Save(ChatUiState state);
}
