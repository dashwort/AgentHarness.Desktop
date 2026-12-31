using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class MessageViewModel(WorkspaceViewModel state, IWorkspaceDialogs dialogs, DraftViewModel drafts,
    NavigationViewModel navigation, RunViewModel runs, ConnectionViewModel connections, IAttachmentReader attachments)
{
    private bool _starting;

    internal async Task SendOrStopAsync(bool stopIfRunning = false)
    {
        if (state.Selected == null)
        {
            return;
        }

        if (stopIfRunning && state.IsRunning)
        {
            Interrupt();

            return;
        }

        if (_starting)
        {
            return;
        }

        if (!state.IsRunning && state.Runs.Count > 0)
        {
            state.Report("Another chat is running. Stop it before starting a new run.");

            return;
        }

        await SubmitAsync(state.Selected);
    }

    internal async Task ResumeQueueAsync(string id)
    {
        if (await connections.ReadyChatAsync(id) != null)
        {
            await runs.SendNextAsync(id);
        }
    }

    internal void Interrupt()
    {
        if (state.Selected != null && state.Runs.TryGetValue(state.Selected, out var running))
        {
            state.PausedQueues.Add(state.Selected);

            running.Cancel();

            state.UpdateIndicators(state.Library.Get(state.Selected));
        }
    }

    private async Task SubmitAsync(string id)
    {
        string text = state.Composer.Trim();

        var draft = drafts.Draft(id);

        if (string.IsNullOrWhiteSpace(text) && draft.Files.Count == 0)
        {
            return;
        }

        _starting = true;

        try
        {
            await SendAsync(id, text, [.. draft.Files], draft.Editing);
        }
        finally
        {
            _starting = false;
        }
    }

    private bool DraftChanged(string id, string text, string[] files)
    {
        bool changed = state.Selected != id || state.Composer.Trim() != text || !drafts.Draft(id).Files.SequenceEqual(files);

        return changed;
    }

    private async Task SendAsync(string id, string text, string[] files, int? editing)
    {
        var active = state.Runs.GetValueOrDefault(id);

        var submitted = drafts.CaptureSubmission(id);

        string? snapshot = submitted.AttachmentContent;

        string attachment = snapshot ?? await attachments.ReadAsync(files);

        if (DraftChanged(id, text, files))
        {
            return;
        }

        if (active != null && active != state.Runs.GetValueOrDefault(id))
        {
            state.Report("Reply finished. Press Enter to send.");

            return;
        }

        var source = await connections.ReadyChatAsync(id);

        if (source == null || DraftChanged(id, text, files))
        {
            return;
        }

        if (editing.HasValue)
        {
            source = await PrepareBranchAsync(source, editing);
        }

        var user = new ChatMessage(ChatRole.User, text, files)
        {
            AttachmentContent = attachment
        };

        if (state.IsRunning && state.CurrentProject is { } project)
        {
            state.Queue.Add(new(id, user, project));

            drafts.ClearSubmitted(submitted);

            state.Refresh();

            return;
        }

        await runs.SendAsync(source, user, submitted);
    }

    private async Task<ChatConversation> PrepareBranchAsync(ChatConversation source, int? editing)
    {
        int count = editing ?? 0;

        var branch = ChatConversation.Create(source.Title + " · branch", source.Workspace, source.Model) with
        {
            Options = source.Options,
            Messages = source.Messages.Take(count).ToArray()
        };

        state.Library.Put(branch);

        await state.Library.SaveAsync(branch.Id);

        navigation.SwitchTo(branch.Id, checkConnection: false);

        var result = state.Library.Get(branch.Id);

        return result;
    }

    internal void MessageAction(string action, int index)
    {
        if (state.Selected == null || state.Runs.ContainsKey(state.Selected))
        {
            return;
        }

        var chat = state.Library.Get(state.Selected);

        if (action == "Edit")
        {
            var draft = drafts.Draft(chat.Id);

            draft.Text = chat.Messages[index].Text;

            draft.Editing = index;

            draft.Files.Clear();

            draft.Files.AddRange(chat.Messages[index].Files ?? []);

            draft.AttachmentSnapshot = chat.Messages[index].AttachmentContent;

            state.Composer = draft.Text;

            state.RefreshAttachments();

            state.FocusComposer();

            return;
        }

        _ = HandleActionAsync(action, index, chat);
    }

    private async Task HandleActionAsync(string action, int index, ChatConversation chat)
    {
        try
        {
            switch (action)
            {
                case "Branch":
                    await BranchAsync(chat, index);

                    break;
                case "Retry" when index > 0:
                    await RetryAsync(chat.Id, index);

                    break;
                case "Resume" when index > 0:
                    await ResumeAsync(chat.Id, index);

                    break;
            }
        }
        catch (Exception error)
        {
            state.Report("Error · " + error.Message);
        }
    }

    private async Task BranchAsync(ChatConversation chat, int index)
    {
        var branch = chat.BranchAt(index);

        var last = branch.Messages[^1];

        if (last.Role == ChatRole.User)
        {
            branch = branch with
            {
                Messages = branch.Messages[..^1]
            };
        }

        state.Library.Put(branch);

        await state.Library.SaveAsync(branch.Id);

        drafts.StoreDraft();

        if (last.Role == ChatRole.User)
        {
            drafts.Draft(branch.Id).Text = last.Text;

            drafts.Draft(branch.Id).Files.AddRange(last.Files ?? []);

            drafts.Draft(branch.Id).AttachmentSnapshot = last.AttachmentContent;
        }

        navigation.SwitchTo(branch.Id);
    }

    private async Task RetryAsync(string id, int index)
    {
        var chat = await connections.ReadyChatAsync(id);

        if (chat == null)
        {
            return;
        }

        var user = chat.Messages[index - 1];

        if (user.Role != ChatRole.User)
        {
            return;
        }

        var reply = chat.Messages[index];

        if (ChatProgress.NeedsRetryReview(reply))
        {
            if (!await ConfirmReviewAsync(chat, reply))
            {
                return;
            }
        }

        var branch = ChatConversation.Create(chat.Title + " · retry", chat.Workspace, chat.Model) with
        {
            Options = chat.Options,
            Messages = chat.Messages.Take(index).ToArray()
        };

        state.Library.Put(branch);

        await state.Library.SaveAsync(branch.Id);

        navigation.SwitchTo(branch.Id, checkConnection: false);

        var prior = state.Library.Get(branch.Id);

        var updated = prior with
        {
            Messages = [.. prior.Messages, new(ChatRole.Assistant, "") { Status = "Running", ModelLabel = ConversationLabels.ModelName(prior, state.Providers) }]
        };

        await runs.BeginAsync(prior, updated, user);
    }

    private async Task ResumeAsync(string id, int index)
    {
        var chat = await connections.ReadyChatAsync(id);

        if (chat == null || !ChatProgress.CanResume(chat, index))
        {
            return;
        }

        var response = chat.Messages[index];

        if (ChatProgress.NeedsResumeReview(response) && !await ConfirmReviewAsync(chat, response))
        {
            return;
        }

        var messages = chat.Messages.ToArray();

        messages[index] = response with
        {
            Status = "Running",
            Text = ""
        };

        await runs.BeginAsync(chat, chat with
        {
            Messages = messages
        }, chat.Messages[index - 1], response.SessionId);
    }

    private async Task<bool> ConfirmReviewAsync(ChatConversation chat, ChatMessage reply)
    {
        string notice = dialogs.Text("ReviewWorkspaceNotice") + "\n\n" + ChatProgress.Inspection(reply);

        bool confirmed = await dialogs.ConfirmAsync(dialogs.Text("ReviewWorkspaceTitle"), notice.Trim(), dialogs.Text("Reviewed"));

        bool current = state.Selected == chat.Id && state.SelectedChat == chat && state.Runs.Count == 0;

        bool allowed = confirmed && current;

        return allowed;
    }
}
