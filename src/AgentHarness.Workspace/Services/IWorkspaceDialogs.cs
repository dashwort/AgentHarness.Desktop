using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.Services;

internal interface IWorkspaceDialogs
{
    string Text(string key);

    Task<string?> ProjectFolderAsync();

    Task<string?> FolderAsync();

    Task<string[]> FilesAsync();

    Task ExportAsync(ChatConversation chat);

    Task<string?> RenameAsync(string title);

    Task<bool> ConfirmAsync(string title, string text, string action);

    Task<SettingsSelection?> SettingsAsync(ChatModelOptions options, bool manage);

    Task ErrorAsync(string message);
}
