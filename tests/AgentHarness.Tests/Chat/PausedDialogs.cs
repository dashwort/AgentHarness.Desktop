using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Tests.Chat;

internal sealed class PausedDialogs : IWorkspaceDialogs
{
    internal TaskCompletionSource<bool> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal string? Notice
    {
        get; private set;
    }

    public Task<bool> ConfirmAsync(string title, string text, string action)
    {
        Notice = text;

        return Decision.Task;
    }

    public string Text(string key) => key;

    public Task<string?> ProjectFolderAsync()
    {
        throw new NotSupportedException();
    }

    public Task<string?> FolderAsync()
    {
        throw new NotSupportedException();
    }

    public Task<string[]> FilesAsync()
    {
        throw new NotSupportedException();
    }

    public Task ExportAsync(ChatConversation chat)
    {
        throw new NotSupportedException();
    }

    public Task<string?> RenameAsync(string title)
    {
        throw new NotSupportedException();
    }

    internal bool SettingsRequested
    {
        get; private set;
    }

    internal SettingsSelection? Selection
    {
        get; set;
    }

    public Task<SettingsSelection?> SettingsAsync(ChatModelOptions options, bool manage)
    {
        SettingsRequested = true;

        var result = Task.FromResult(Selection);

        return result;
    }

    public Task ErrorAsync(string message)
    {
        throw new NotSupportedException();
    }
}
