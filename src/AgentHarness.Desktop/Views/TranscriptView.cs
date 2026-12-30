using AgentHarness.Chat.Approval;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

using AgentHarness.Workspace.ViewModels;

namespace AgentHarness.Desktop.Views;

internal sealed class TranscriptView(MainWindow window, WorkspaceViewModel state, DraftViewModel drafts, MessageViewModel messages)
{
    private MessageCard? _stream;
    private string? _renderedId;
    private int _renderVersion;
    private UIElement? _approvalView;
    private PendingApproval? _shownApproval;

    internal void Bind()
    {
        state.SavingPosition += SavePosition;

        state.RunChanged += OnChanged;

        state.ProgressChanged += (message, progress) => _stream?.Update(message, progress);

        state.ScrollRequested += () => window.DispatcherQueue.TryEnqueue(ScrollBottom);
    }

    private void SavePosition()
    {
        if (_renderedId != null)
        {
            drafts.Draft(_renderedId).ScrollOffset = window.Transcript.VerticalOffset;
        }
    }

    internal void RenderWithPosition(ChatConversation chat, RunPresentation run)
    {
        bool follow = false;

        if (_renderedId != null)
        {
            drafts.Draft(_renderedId).ScrollOffset = window.Transcript.VerticalOffset;

            follow = _renderedId == chat.Id && NearEnd();
        }

        _renderedId = chat.Id;

        int version = ++_renderVersion;

        double offset = drafts.Draft(chat.Id).ScrollOffset ?? 0;

        window.JumpLatest.Visibility = Visibility.Collapsed;

        RenderTranscript(chat, run);

        window.DispatcherQueue.TryEnqueue(() =>
        {
            if (version != _renderVersion)
            {
                return;
            }

            window.Transcript.UpdateLayout();

            double target = follow ? window.Transcript.ScrollableHeight : offset;

            window.Transcript.ChangeView(null, target, null, true);
        });
    }

    private bool NearEnd()
    {
        bool near = ChatReadingPosition.NearEnd(window.Transcript.VerticalOffset, window.Transcript.ScrollableHeight);

        return near;
    }

    internal void UpdateScrollIndicator()
    {
        drafts.MarkUiChanged();

        if (NearEnd())
        {
            window.JumpLatest.Visibility = Visibility.Collapsed;
        }
    }

    internal void JumpToLatest()
    {
        ScrollBottom();
    }

    private void RenderTranscript(ChatConversation chat, RunPresentation run)
    {
        window.MessagesPanel.Children.Clear();

        _stream = null;

        _approvalView = null;

        _shownApproval = null;

        bool running = run.Button.Running;

        if (chat.Messages.Length == 0)
        {
            Welcome();

            return;
        }

        for (int index = 0; index < chat.Messages.Length; index++)
        {
            bool stream = running && index == chat.Messages.Length - 1;

            var message = chat.Messages[index];

            if (stream)
            {
                message = run.Message!;
            }

            var card = new MessageCard(message, index, messages.MessageAction, drafts.Draft(chat.Id).Expanded, drafts.MarkUiChanged,
                stream ? chat.Options.Progress : null, ChatProgress.CanResume(chat, index));

            window.MessagesPanel.Children.Add(card);

            if (stream)
            {
                _stream = card;
            }
        }

        if (running)
        {
            RefreshApproval(run.Approval);
        }
    }

    private void RefreshApproval(PendingApproval? pending)
    {
        if (ReferenceEquals(pending, _shownApproval))
        {
            return;
        }

        if (_approvalView != null)
        {
            window.MessagesPanel.Children.Remove(_approvalView);
        }

        _shownApproval = pending;

        _approvalView = null;

        if (pending != null)
        {
            _approvalView = ApprovalView.Create(pending, () => RefreshApproval(null));

            window.MessagesPanel.Children.Add(_approvalView);

            ScrollBottom();
        }
    }

    private void Welcome()
    {
        var panel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 50, 0, 0) };

        panel.Children.Add(Ui.Text(DesktopText.Get("WelcomeTitle"), 25));

        panel.Children.Add(Ui.Text(DesktopText.Get("WelcomeNotice"), 15, true));

        foreach (string prompt in new[] { "Review this workspace", "Explain the project architecture", "Find and fix a bug" })
        {
            panel.Children.Add(Ui.Button(prompt, () => window.Composer.Text = prompt));
        }

        window.MessagesPanel.Children.Add(panel);
    }

    private void ScrollBottom()
    {
        window.Transcript.UpdateLayout();

        window.Transcript.ChangeView(null, window.Transcript.ScrollableHeight, null, true);

        window.JumpLatest.Visibility = Visibility.Collapsed;
    }

    internal void OnChanged(string id)
    {
        if (state.Selected != id || !state.IsRunning || state.SelectedChat is not { } chat)
        {
            return;
        }

        bool atBottom = NearEnd();

        var run = state.Present(chat);

        _stream?.Update(run.Message!, chat.Options.Progress);

        if (atBottom)
        {
            window.DispatcherQueue.TryEnqueue(ScrollBottom);
        }
        else
        {
            window.JumpLatest.Visibility = Visibility.Visible;
        }

        RefreshApproval(run.Approval);

        state.UpdateIndicators(chat);
    }
}
