using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Desktop.Presentation;
using AgentHarness.Desktop.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Controls;

internal sealed class MessageCard : StackPanel
{
    private readonly TurnProgress? _progress;
    private readonly StackPanel _body = new() { Spacing = 9 };
    private readonly TextBlock _stream = Ui.Text("", 15);
    private readonly Action<string, int> _action;
    private readonly int _index;
    private readonly HashSet<string> _expanded;
    private readonly Action _changed;

    internal MessageCard(ChatMessage message, int index, Action<string, int> action, HashSet<string> expanded, Action changed,
        ProgressDetail? streamingDetail, bool canResume)
    {
        _expanded = expanded;

        _changed = changed;

        _action = action;

        _index = index;

        Spacing = 9;

        Children.Add(Header(message));

        Children.Add(_body);

        if (streamingDetail is ProgressDetail detail)
        {
            _progress = new TurnProgress();

            _body.Children.Add(_progress);

            Update(message, detail);

            _body.Children.Add(_stream);

            return;
        }

        Render(message, canResume);
    }

    internal void Update(ChatMessage message, ProgressDetail detail)
    {
        _progress?.Update(message, detail);

        _stream.Text = message.Text;
    }

    private static UIElement Header(ChatMessage message)
    {
        bool user = message.Role == ChatRole.User;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };

        var badgeColor = Ui.Brush("4279E8", "4279E8");

        if (user)
        {
            badgeColor = Ui.Raised;
        }

        var badge = new Border
        {
            Width = 25,
            Height = 25,
            CornerRadius = new CornerRadius(7),
            Background = badgeColor,
            Child = new FontIcon { Glyph = user ? "\uE77B" : "\uE756", FontSize = 14 }
        };

        row.Children.Add(badge);

        string displayName = message.ModelLabel ?? "AgentHarness";

        if (user)
        {
            displayName = DesktopText.Get("You");
        }

        var name = Ui.Text(displayName, 14);

        name.FontWeight = FontWeights.SemiBold;

        name.VerticalAlignment = VerticalAlignment.Center;

        row.Children.Add(name);

        var time = Ui.Text(message.Created.ToLocalTime().ToString("t"), 11, true);

        time.VerticalAlignment = VerticalAlignment.Center;

        row.Children.Add(time);

        return row;
    }

    private void Render(ChatMessage message, bool canResume)
    {
        if (message.Role == ChatRole.User)
        {
            _body.Children.Add(Ui.Box(Ui.Text(message.Text, 15), Ui.Surface));

            if (message.Files?.Length > 0)
            {
                _body.Children.Add(Ui.Text("Attached: " + string.Join(", ", message.Files.Select(Path.GetFileName)), 12, true));
            }
        }
        else
        {
            AddProgress(message);

            MarkdownView.Render(_body, message.Text);

            AddDetails(message);
        }

        Children.Add(Actions(message, canResume));
    }

    private void AddProgress(ChatMessage message)
    {
        if (message.ElapsedSeconds == null && message.Activities.Length == 0 && string.IsNullOrWhiteSpace(message.Summary))
        {
            if (message.Status != null && message.Status != "Completed")
            {
                _body.Children.Add(Ui.Text(message.Status, 13, true));
            }

            return;
        }

        string details = ChatProgress.Details(message);

        if (message.Status != null && message.Status != "Completed")
        {
            details = (details + "\n" + message.Status).Trim();
        }

        var progress = new TurnProgress();

        progress.Finish(ChatProgress.Finished(message), details);

        _body.Children.Add(progress);
    }

    private void AddDetails(ChatMessage message)
    {
        var inspection = ChatProgress.Inspection(message);

        if (inspection.Length > 0)
        {
            var text = Ui.Text(inspection, 12, true);

            text.IsTextSelectionEnabled = true;

            _body.Children.Add(text);
        }

        if (message.Diff != null)
        {
            _body.Children.Add(DiffView(message.Diff));
        }
    }

    internal static UIElement DiffView(ChatDiff diff)
    {
        var panel = new StackPanel { Spacing = 6 };

        panel.Children.Add(Ui.Text(diff.Path, 13));

        AddDiffLines(panel, diff.Old, "− ", false);

        AddDiffLines(panel, diff.New, "+ ", true);

        var box = Ui.Box(panel, Ui.Code, 10);

        return box;
    }

    private static void AddDiffLines(Panel panel, string text, string prefix, bool added)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        foreach (var line in text.Split('\n').Take(80))
        {
            var block = Ui.Text(prefix + line.TrimEnd('\r'), 12);

            block.FontFamily = new FontFamily("Consolas");

            if (added)
            {
                block.Foreground = Ui.Brush("85D9A1", "176637");
            }
            else
            {
                block.Foreground = Ui.Brush("FFA4A4", "A51D2D");
            }

            panel.Children.Add(block);
        }
    }

    private Expander Expand(string title, UIElement content)
    {
        string key = _index + ":" + title;

        var expander = new Expander
        {
            Header = title,
            Content = content,
            IsExpanded = _expanded.Contains(key),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };

        expander.Expanding += (_, _) =>
        {
            _expanded.Add(key);

            _changed();
        };

        expander.Collapsed += (_, _) =>
        {
            _expanded.Remove(key);

            _changed();
        };

        return expander;
    }

    private UIElement Actions(ChatMessage message, bool canResume)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };

        row.Children.Add(Ui.ActionButton(DesktopText.Get("Copy"), () => ClipboardActions.Copy(message.Text)));

        string action = message.Role == ChatRole.User ? "Edit" : "Retry";

        row.Children.Add(Ui.ActionButton(DesktopText.Get(action), () => _action(action, _index)));

        if (canResume)
        {
            row.Children.Add(Ui.ActionButton("Resume", () => _action("Resume", _index)));
        }

        row.Children.Add(Ui.ActionButton(DesktopText.Get("Branch"), () => _action("Branch", _index)));

        return row;
    }

}
