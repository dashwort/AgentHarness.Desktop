using AgentHarness.Chat.Models;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ConversationViewModel(WorkspaceViewModel state, IProjectStore projects, IWorkspaceDialogs dialogs,
    DraftViewModel drafts, NavigationViewModel navigation)
{
    private ChatConversation? _deletedChat;
    private int _deleteVersion;

    internal async Task DeleteNavigationAsync(ProjectNavItem nav)
    {
        if (nav.IsProject)
        {
            await DeleteProjectAsync(nav.Workspace);

            return;
        }

        if (nav.ChatId == null || state.Runs.ContainsKey(nav.ChatId))
        {
            return;
        }

        var chat = state.Library.Get(nav.ChatId);

        await state.Library.DeleteAsync(chat.Id);

        _deletedChat = chat;

        int version = ++_deleteVersion;

        state.ShowUndo(true);

        state.Report("Chat deleted");

        _ = ExpireUndoAsync(version);

        if (state.Selected == chat.Id)
        {
            await SelectNextAsync(chat.Workspace);
        }
        else
        {
            state.RefreshList();
        }
    }

    private async Task ExpireUndoAsync(int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));

        if (version == _deleteVersion)
        {
            _deletedChat = null;

            state.ShowUndo(false);
        }
    }

    internal async Task UndoDeleteAsync()
    {
        if (_deletedChat == null)
        {
            return;
        }

        if (state.FindProject(_deletedChat.Workspace) == null)
        {
            _deletedChat = null;

            state.ShowUndo(false);

            return;
        }

        var chat = _deletedChat with
        {
            Revision = 0
        };

        state.Library.Put(chat);

        await state.Library.SaveAsync(chat.Id);

        _deletedChat = null;

        _deleteVersion++;

        state.ShowUndo(false);

        navigation.SwitchTo(chat.Id);
    }

    private async Task DeleteProjectAsync(string folder)
    {
        drafts.StoreDraft();

        var chats = state.Library.All.Where(c => WorkspaceProject.SameFolder(c.Workspace, folder)).ToArray();

        if (chats.Any(c => state.Runs.ContainsKey(c.Id)))
        {
            state.Report("Stop the running chat before deleting this project.");

            return;
        }

        bool confirmed = await dialogs.ConfirmAsync("Delete project?",
            "Remove this project and its saved chats? The folder and its files will remain.", "Delete project");

        if (!confirmed)
        {
            return;
        }

        foreach (var chat in chats)
        {
            await state.Library.DeleteAsync(chat.Id);
        }

        projects.Remove(folder);

        state.Projects = projects.Load();

        if (_deletedChat != null && WorkspaceProject.SameFolder(_deletedChat.Workspace, folder))
        {
            _deletedChat = null;

            _deleteVersion++;

            state.ShowUndo(false);
        }

        if (WorkspaceProject.SameFolder(state.Workspace, folder))
        {
            await SelectNextAsync(null);
        }
        else
        {
            state.RefreshList();
        }
    }

    private async Task SelectNextAsync(string? folder)
    {
        state.Selected = null;

        var next = state.Library.All.FirstOrDefault(c => folder != null && WorkspaceProject.SameFolder(c.Workspace, folder));

        if (next != null)
        {
            navigation.SwitchTo(next.Id);

            return;
        }

        if (folder != null && state.FindProject(folder) != null)
        {
            state.Workspace = folder;

            await navigation.NewAsync();

            return;
        }

        next = state.Library.All.FirstOrDefault(c => state.FindProject(c.Workspace) != null);

        if (next != null)
        {
            navigation.SwitchTo(next.Id);

            return;
        }

        state.RefreshList();

        state.Clear();
    }

    internal async Task FolderAsync()
    {
        if (state.Selected == null || state.Runs.ContainsKey(state.Selected))
        {
            return;
        }

        string id = state.Selected;

        var folder = await dialogs.FolderAsync();

        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        projects.ValidateFolder(folder);

        var chat = state.Library.Get(id);

        state.Library.Put(chat with
        {
            Workspace = folder
        });

        await state.Library.SaveAsync(id);

        if (state.Selected == id)
        {
            state.Workspace = folder;

            state.Refresh();
        }
    }

    internal async Task RenameAsync()
    {
        if (state.Selected == null)
        {
            return;
        }

        string id = state.Selected;

        var chat = state.Library.Get(id);

        var title = await dialogs.RenameAsync(chat.Title);

        if (title == null)
        {
            return;
        }

        state.Library.Put(state.Library.Get(id) with
        {
            Title = title
        });

        await state.Library.SaveAsync(id);

        state.RefreshList();

        state.Refresh();
    }

    internal async Task ExportAsync()
    {
        if (state.Selected != null)
        {
            await dialogs.ExportAsync(state.Library.Get(state.Selected));
        }
    }

    internal async Task DeleteAsync()
    {
        if (state.Selected == null || state.Runs.ContainsKey(state.Selected))
        {
            return;
        }

        string id = state.Selected;

        bool confirmed = await dialogs.ConfirmAsync(dialogs.Text("DeleteConversationTitle"),
            dialogs.Text("DeleteConversationNotice"), dialogs.Text("Delete"));

        if (!confirmed)
        {
            return;
        }

        await state.Library.DeleteAsync(id);

        state.Selected = null;

        var next = state.Library.All.FirstOrDefault(c => state.FindProject(c.Workspace) != null);

        if (next == null)
        {
            await navigation.NewAsync();
        }
        else
        {
            navigation.SwitchTo(next.Id);
        }
    }
}
