using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class MessageViewModel(WorkspaceViewModel state, IWorkspaceDialogs dialogs, DraftViewModel drafts,
    NavigationViewModel navigation, RunViewModel runs, ConnectionViewModel connections, IAttachmentReader attachments)
{
    private bool _starting;

    internal async Task SendOrStopAsync(bool stopIfRunning = true)
    {
        if (state.Selected == null || _starting)
        {
            return;
        }

        if (state.Runs.TryGetValue(state.Selected, out var running))
        {
            if (stopIfRunning)
            {
                running.Cancel();
            }

            state.UpdateIndicators(state.Library.Get(state.Selected));

            return;
        }

        if (state.Runs.Count > 0)
        {
            state.Report("Another chat is running. Stop it before starting a new run.");

            return;
        }

        string text = state.Composer.Trim();

        var draft = drafts.Draft(state.Selected);

        if (string.IsNullOrWhiteSpace(text) && draft.Files.Count == 0)
        {
            return;
        }

        _starting = true;

        try
        {
            await SendAsync(state.Selected, text, [.. draft.Files], draft.Editing);
        }
        finally
        {
            _starting = false;
        }
    }

    private async Task SendAsync(string id, string text, string[] files, int? editing)
    {
        var submitted = drafts.CaptureSubmission(id);

        string? snapshot = submitted.AttachmentContent;

        string attachment = snapshot ?? await attachments.ReadAsync(files);

        if (state.Selected != id || state.Composer.Trim() != text || !drafts.Draft(id).Files.SequenceEqual(files))
        {
            return;
        }

        var source = state.Library.Get(id);

        if (!await connections.CanSendAsync(source))
        {
            return;
        }

        if (editing.HasValue)
        {
            source = await PrepareBranchAsync(source, editing);
        }

        var prior = source;

        var user = new ChatMessage(ChatRole.User, text, files)
        {
            AttachmentContent = attachment
        };

        string title = source.Title;

        if (source.Messages.Length == 0)
        {
            title = ConversationLabels.Title(text, files);
        }

        var updated = source with
        {
            Title = title,
            Messages = [.. source.Messages, user, new(ChatRole.Assistant, "") { Status = "Running", ModelLabel = ConversationLabels.ModelName(source, state.Providers) }]
        };

        await runs.BeginAsync(prior, updated, user, submitted: submitted);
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

        navigation.SwitchTo(branch.Id);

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
                    await RetryAsync(chat, index);

                    break;
                case "Resume" when index > 0:
                    await ResumeAsync(chat, index);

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

    private async Task RetryAsync(ChatConversation chat, int index)
    {
        if (!await connections.CanSendAsync(chat))
        {
            return;
        }

        var user = chat.Messages[index - 1];

        if (user.Role != ChatRole.User)
        {
            return;
        }

        var reply = chat.Messages[index];

        if (reply.RequiresWorkspaceReview || reply.PendingOperationId != null)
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

        drafts.StoreDraft();

        navigation.SwitchTo(branch.Id);

        var prior = state.Library.Get(branch.Id);

        var updated = prior with
        {
            Messages = [.. prior.Messages, new(ChatRole.Assistant, "") { Status = "Running", ModelLabel = ConversationLabels.ModelName(prior, state.Providers) }]
        };

        await runs.BeginAsync(prior, updated, user);
    }

    private async Task ResumeAsync(ChatConversation chat, int index)
    {
        if (index != chat.Messages.Length - 1 || !await connections.CanSendAsync(chat))
        {
            return;
        }

        var response = chat.Messages[index];

        if (!ChatProgress.CanResume(response) || chat.Messages[index - 1].Role != ChatRole.User)
        {
            return;
        }

        if (!await ConfirmReviewAsync(chat, response))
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
