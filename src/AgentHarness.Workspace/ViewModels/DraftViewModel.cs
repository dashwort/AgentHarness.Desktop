using AgentHarness.Chat.Models;
using AgentHarness.Chat.ConversationState;
using AgentHarness.Workspace.Services;
using AgentHarness.Workspace.WorkspaceState;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class DraftViewModel(WorkspaceViewModel state, DesktopUiState uiState, IWorkspaceDialogs dialogs)
{
    private readonly Dictionary<string, ChatDraft> _drafts = [];

    private int _uiRevision;
    private int _savedUiRevision;
    private bool _savingUi;
    private DateTimeOffset _uiChanged = DateTimeOffset.UtcNow;

    internal bool CanSave
    {
        get; private set;
    }

    internal void SaveWhenIdle()
    {
        bool dirty = _uiRevision != _savedUiRevision && DateTimeOffset.UtcNow - _uiChanged > TimeSpan.FromSeconds(1);

        if (CanSave && !_savingUi && dirty)
        {
            _ = SaveUiStateAsync();
        }
    }

    internal async Task AttachAsync()
    {
        if (state.Selected == null)
        {
            return;
        }

        string id = state.Selected;

        var paths = await dialogs.FilesAsync();

        var draft = Draft(id);

        foreach (var path in paths)
        {
            if (!draft.Files.Contains(path))
            {
                draft.Files.Add(path);

                draft.AttachmentSnapshot = null;
            }
        }

        if (state.Selected == id)
        {
            state.RefreshAttachments();
        }
    }

    internal void StoreDraft()
    {
        if (state.Selected != null)
        {
            Draft(state.Selected).Text = state.Composer;
        }
    }

    internal void MarkUiChanged()
    {
        if (state.Selected == null)
        {
            return;
        }

        _uiRevision++;

        _uiChanged = DateTimeOffset.UtcNow;
    }

    internal async Task<ChatUiState?> RestoreUiStateAsync()
    {
        try
        {
            var snapshot = await Task.Run(uiState.Load);

            if (snapshot != null)
            {
                RestoreDrafts(snapshot);
            }

            CanSave = true;

            return snapshot;
        }
        catch (Exception error)
        {
            state.Report("Draft recovery failed · " + error.Message);

            return null;
        }
    }

    private void RestoreDrafts(ChatUiState snapshot)
    {
        var ids = state.Library.All.Select(chat => chat.Id).ToHashSet();

        foreach (var saved in snapshot.Drafts.Where(draft => ids.Contains(draft.Id)))
        {
            var draft = Draft(saved.Id);

            draft.Text = saved.Text;

            draft.Files.AddRange(saved.Files);

            draft.AttachmentSnapshot = saved.AttachmentContent;

            draft.ScrollOffset = saved.ScrollOffset;

            draft.Expanded.UnionWith(saved.Expanded);

            int? editing = saved.Editing;

            if (editing >= 0 && editing < state.Library.Get(saved.Id).Messages.Length)
            {
                draft.Editing = editing;
            }
        }
    }

    private ChatUiState CaptureUiState()
    {
        StoreDraft();

        state.CapturePosition();

        var ids = state.Library.All.Select(chat => chat.Id).ToHashSet();

        var drafts = _drafts.Where(pair => ids.Contains(pair.Key))
            .Select(pair => SnapshotDraft(pair.Key, pair.Value)).ToArray();

        var snapshot = new ChatUiState(state.Selected, drafts);

        return snapshot;
    }

    private static ChatDraftSnapshot SnapshotDraft(string id, ChatDraft draft)
    {
        var snapshot = new ChatDraftSnapshot(id, draft.Text, [.. draft.Files], draft.AttachmentSnapshot,
            draft.Editing, draft.ScrollOffset, [.. draft.Expanded]);

        return snapshot;
    }

    private async Task SaveUiStateAsync()
    {
        _savingUi = true;

        int revision = _uiRevision;

        try
        {
            var snapshot = CaptureUiState();

            await Task.Run(() => uiState.Save(revision, snapshot));

            _savedUiRevision = revision;
        }
        catch (Exception error)
        {
            _uiChanged = DateTimeOffset.UtcNow;

            state.Report("Draft save failed · " + error.Message);
        }
        finally
        {
            _savingUi = false;
        }
    }

    internal void RestoreDraft()
    {
        if (state.Selected == null)
        {
            return;
        }

        state.Composer = Draft(state.Selected).Text;

        state.RefreshAttachments();
    }

    internal ChatDraft Draft(string id)
    {
        if (!_drafts.TryGetValue(id, out var draft))
        {
            draft = new();

            _drafts[id] = draft;
        }

        return draft;
    }

    internal void RemoveFile(string path)
    {
        if (state.Selected != null)
        {
            Draft(state.Selected).Files.Remove(path);

            Draft(state.Selected).AttachmentSnapshot = null;

            state.RefreshAttachments();
        }
    }

    internal void CancelEdit()
    {
        if (state.Selected != null)
        {
            Draft(state.Selected).Editing = null;

            Draft(state.Selected).AttachmentSnapshot = null;

            Draft(state.Selected).Files.Clear();

            state.Composer = "";

            state.RefreshAttachments();
        }
    }

    internal ChatDraftSnapshot CaptureSubmission(string id)
    {
        StoreDraft();

        var submission = SnapshotDraft(id, Draft(id));

        return submission;
    }

    internal void ClearSubmitted(ChatDraftSnapshot submitted)
    {
        StoreDraft();

        var draft = Draft(submitted.Id);

        bool changed = draft.Text != submitted.Text || draft.Editing != submitted.Editing;

        if (changed || draft.AttachmentSnapshot != submitted.AttachmentContent || !draft.Files.SequenceEqual(submitted.Files))
        {
            return;
        }

        draft.Text = "";

        draft.Files.Clear();

        draft.Editing = null;

        draft.AttachmentSnapshot = null;

        if (state.Selected == submitted.Id)
        {
            RestoreDraft();
        }

        MarkUiChanged();
    }

    internal void RecoverFailure(ChatConversation chat, string status)
    {
        if (!status.StartsWith("Failed", StringComparison.Ordinal))
        {
            return;
        }

        StoreDraft();

        var last = chat.Messages[^2];

        var draft = Draft(chat.Id);

        if (draft.Text.Length == 0 && last.Role == ChatRole.User && draft.Files.Count == 0)
        {
            draft.Text = last.Text;

            draft.Files.Clear();

            draft.Files.AddRange(last.Files ?? []);

            draft.AttachmentSnapshot = last.AttachmentContent;

            draft.Editing = chat.Messages.Length - 2;

            if (state.Selected == chat.Id)
            {
                RestoreDraft();
            }
        }
    }

    internal bool PrepareForUpdate()
    {
        if (state.Runs.Count != 0 || state.Queue.Count != 0)
        {
            return false;
        }

        if (!CanSave)
        {
            throw new InvalidOperationException("Resolve draft recovery before updating Studio.");
        }

        uiState.Save(++_uiRevision, CaptureUiState());

        _savedUiRevision = _uiRevision;

        return true;
    }

    internal void StopAll()
    {

        try
        {
            if (CanSave)
            {
                uiState.Save(++_uiRevision, CaptureUiState());
            }
        }
        catch (Exception)
        {
            // Closing must still cancel active runs if preferences cannot be saved.
        }

        foreach (var run in state.Runs.Values)
        {
            run.Cancel();
        }
    }
}
