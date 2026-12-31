using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using Microsoft.UI.Xaml.Controls;
using AgentHarness.Desktop.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml;

using AgentHarness.Workspace.ViewModels;

namespace AgentHarness.Desktop.Views;

internal sealed class WorkspaceView(MainWindow window, WorkspaceViewModel state, DraftViewModel drafts,
    ConnectionViewModel connections, NavigationViewModel navigation, TranscriptView transcript, MessageViewModel messages)
{
    private readonly TaskPlanView _plan = new(window);

    internal void Bind()
    {
        transcript.Bind();

        state.ComposerChanged += value => window.Composer.Text = value;

        state.FocusRequested += () => window.Composer.Focus(FocusState.Programmatic);

        state.ConversationChanged += Render;

        state.NavigationChanged += RenderList;

        state.Cleared += RenderEmpty;

        state.StatusChanged += message => window.StatusLabel.Text = message;

        state.UndoChanged += ToggleUndo;

        state.AttachmentsChanged += RenderAttachments;

        state.IndicatorsChanged += UpdateIndicators;

        state.ConnectionChanged += ShowConnection;
    }

    private void ToggleUndo(bool visible)
    {
        window.UndoDelete.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowConnection(string? message, ProviderAction action)
    {
        window.ConnectionText.Text = message ?? "";

        window.ConnectionAction.Content = action switch
        {
            ProviderAction.Retry => "Retry",
            ProviderAction.ChooseModel => "Choose model",
            ProviderAction.ReplaceModel => "Choose another model",
            _ => "Open Settings"
        };

        window.ConnectionNotice.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderList()
    {
        state.Refreshing = true;

        try
        {
            var items = navigation.Items(window.SearchBox.Text.Trim());

            RenderLibrary();

            window.ChatList.ItemsSource = items;

            window.ChatList.SelectedItem = items.FirstOrDefault(item => item.ChatId != null && item.ChatId == state.Selected);
        }
        finally
        {
            state.Refreshing = false;
        }
    }

    private void RenderLibrary()
    {
        var library = navigation.ProjectLibrary;

        window.ProjectHome.Visibility = library.Visible ? Visibility.Visible : Visibility.Collapsed;

        window.ChatPane.Visibility = library.Visible ? Visibility.Collapsed : Visibility.Visible;

        window.Inspector.Visibility = library.Visible ? Visibility.Collapsed : Visibility.Visible;

        if (!library.Visible)
        {
            window.ProjectCards.ItemsSource = null;

            return;
        }

        window.LibraryTitle.Text = library.Archived ? "Archived projects" : "All projects";

        window.ArchiveToggle.Content = library.Archived ? "All projects" : "Archived";

        string query = window.SearchBox.Text.Trim();

        var cards = library.Cards(query);

        window.ProjectCards.ItemsSource = cards;

        window.LibraryEmpty.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        window.LibraryEmpty.Text = library.Archived ? "No archived projects" : "Choose New project to open or create a folder.";

        if (query.Length > 0)
        {
            window.LibraryEmpty.Text = "No matching projects or chats";
        }
    }

    internal void Render()
    {
        if (state.SelectedChat is not { } chat)
        {
            return;
        }

        window.ChatTitle.Text = chat.Title;

        window.ChatFolder.Text = chat.Workspace;

        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(window.ChatFolder, chat.Workspace);

        window.ModelLabel.Text = state.ModelLabel(chat);

        var run = state.Present(chat);

        ToolTipService.SetToolTip(window.PermissionButton, state.PermissionLabel);

        window.PermissionIcon.Glyph = state.CurrentProject?.Access switch
        {
            Profile.ReadOnly => "\uE890",
            Profile.FullAccess => "\uE785",
            _ => "\uE8B7"
        };

        RenderQueue(chat.Id);

        window.Composer.IsEnabled = run.Button.HasProject;

        connections.ShowConnection(chat);

        window.FooterLabel.Text = chat.Options.Provider + " · " + chat.Options.Window.ToString("N0") + " context";

        transcript.RenderWithPosition(chat, run);

        ShowRun(chat, run);
    }

    private void RenderQueue(string id)
    {
        var panel = window.QueuePanel;

        panel.Children.Clear();

        var items = state.Queue.Where(item => item.Id == id).ToArray();

        window.QueueScroll.Visibility = items.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (items.Length == 0)
        {
            return;
        }

        if (state.IsRunning)
        {
            bool paused = state.PausedQueues.Contains(id);

            string heading = paused ? "Queue paused" : "Queued";

            panel.Children.Add(Ui.Text(heading, 12, true));
        }
        else
        {
            panel.Children.Add(Ui.Button("Resume queue", () => window.Run(() => messages.ResumeQueueAsync(id))));
        }

        foreach (var item in items)
        {
            panel.Children.Add(QueueRow(item));
        }
    }

    private Grid QueueRow(QueuedMessage item)
    {
        var row = new Grid { ColumnSpacing = 8 };

        row.ColumnDefinitions.Add(new ColumnDefinition());

        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        string label = item.Message.Text;

        if (item.Message.Files is { Length: > 0 } files)
        {
            label += "  " + string.Join(", ", files.Select(Path.GetFileName));
        }

        var preview = Ui.Text(label, 13);

        preview.MaxLines = 2;

        preview.TextTrimming = TextTrimming.CharacterEllipsis;

        preview.VerticalAlignment = VerticalAlignment.Center;

        row.Children.Add(preview);

        var remove = Ui.ActionButton("×", () =>
        {
            state.Queue.Remove(item);

            if (!state.Queue.Any(other => other.Id == item.Id))
            {
                state.PausedQueues.Remove(item.Id);
            }

            RenderQueue(item.Id);
        });

        AutomationProperties.SetName(remove, "Remove queued message");

        ToolTipService.SetToolTip(remove, "Remove queued message");

        Grid.SetColumn(remove, 1);

        row.Children.Add(remove);

        return row;
    }

    private void RenderEmpty()
    {
        navigation.ProjectLibrary.Show();

        window.ChatTitle.Text = "Select a project";

        window.Composer.IsEnabled = false;

        window.SendButton.IsEnabled = false;

        window.MessagesPanel.Children.Clear();

        window.MessagesPanel.Children.Add(Ui.Text("Create a project by selecting a folder.", 20));
    }

    private void RenderAttachments()
    {
        drafts.MarkUiChanged();

        window.AttachmentPanel.Children.Clear();

        if (state.Selected == null)
        {
            return;
        }

        var draft = drafts.Draft(state.Selected);

        foreach (var path in draft.Files)
        {
            var chip = Ui.Button(Path.GetFileName(path) + "  ×", () => drafts.RemoveFile(path));

            window.AttachmentPanel.Children.Add(chip);
        }

        if (draft.Editing.HasValue)
        {
            window.AttachmentPanel.Children.Add(Ui.Button("Editing · cancel", drafts.CancelEdit));
        }
    }

    private void UpdateIndicators(ChatConversation chat)
    {
        ShowRun(chat, state.Present(chat));
    }

    private void ShowRun(ChatConversation chat, RunPresentation run)
    {
        window.ChatSubtitle.Text = run.Status;

        window.StatusLabel.Text = run.Status;

        UpdateSendState(run.Button);

        var dot = Ui.Brush("4279E8", "4279E8");

        if (run.Approval != null)
        {
            dot = Ui.Brush("D7A449", "936400");
        }

        window.StatusDot.Fill = dot;

        window.Inspector.Show(run.Message, run.Options);

        _plan.Render(chat, run);
    }

    private void UpdateSendState(SendButtonViewModel button)
    {
        window.Composer.PlaceholderText = button.Running ? "Enter to queue, Shift+Enter to interrupt" : "Enter to send";

        window.SendLabel.Text = button.Label;

        window.SendButton.IsEnabled = button.Enabled;

        AutomationProperties.SetName(window.SendButton, button.AccessibleName);

        window.SendGlyph.Glyph = button.Running ? "\uE71A" : "\uE724";
    }
}
