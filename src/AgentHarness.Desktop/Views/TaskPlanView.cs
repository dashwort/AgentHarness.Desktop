using AgentHarness.Chat.Models;
using AgentHarness.Desktop.Controls;
using AgentHarness.Workspace.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace AgentHarness.Desktop.Views;

internal sealed class TaskPlanView(MainWindow window)
{
    private readonly UISettings _settings = new();

    private TaskProgress? _last;

    private (string Chat, bool Expanded, bool Light, bool Contrast, bool Motion) _layout;

    internal void Render(ChatConversation chat, RunPresentation run)
    {
        window.PlanToggle.IsChecked = chat.Options.PlanVisible;

        if (!chat.Options.PlanVisible || run.Message?.Plan == null)
        {
            Hide();

            return;
        }

        var progress = TaskProgress.Create(run.Message.Plan, run.Button.Running, run.Button.Stopping, run.Approval != null, run.Message.Status);

        if (progress == null)
        {
            Hide();

            return;
        }

        var layout = (chat.Id, chat.Options.PlanExpanded, Ui.Light, Ui.HighContrast, _settings.AnimationsEnabled);

        if (layout == _layout && Matches(progress))
        {
            return;
        }

        _layout = layout;

        _last = progress;

        Show(progress);
    }

    private bool Matches(TaskProgress progress)
    {
        if (_last == null || _last.Status != progress.Status || _last.Detail != progress.Detail)
        {
            return false;
        }

        bool same = _last.Steps.SequenceEqual(progress.Steps);

        return same;
    }

    private void Hide()
    {
        _last = null;

        window.PlanPanel.Visibility = Visibility.Collapsed;

        window.PlanSteps.Children.Clear();
    }

    private void Show(TaskProgress progress)
    {
        window.PlanPanel.Visibility = Visibility.Visible;

        window.PlanCount.Text = progress.Count;

        window.PlanLayout.Content = _layout.Expanded ? "Collapse" : "Show steps";

        AutomationProperties.SetName(window.PlanLayout, _layout.Expanded ? "Collapse task plan" : "Expand task plan");

        window.PlanSteps.Children.Clear();

        window.PlanScroll.ChangeView(null, 0, null, true);

        if (progress.Steps.Length == 0)
        {
            window.PlanCount.Text = progress.Status;

            window.PlanLayout.Visibility = Visibility.Collapsed;

            window.PlanSteps.Children.Add(Label(progress.Detail, Warning));

            return;
        }

        window.PlanLayout.Visibility = Visibility.Visible;

        if (_layout.Expanded)
        {
            Timeline(progress);

            return;
        }

        FocusStrip(progress);
    }

    private void Timeline(TaskProgress progress)
    {
        for (int index = 0; index < progress.Steps.Length; index++)
        {
            var step = progress.Steps[index];

            var row = Columns();

            row.Children.Add(Marker(step, index, progress.Steps.Length));

            Place(row, StepContent(progress, index, row), 1);

            var label = Label(step.Status, Tone(step));

            label.MaxWidth = 120;

            Place(row, label, 2);

            window.PlanSteps.Children.Add(row);
        }

        if (progress.Finished)
        {
            AddNotice(progress);
        }
    }

    private StackPanel StepContent(TaskProgress progress, int index, Grid row)
    {
        var step = progress.Steps[index];

        var body = new StackPanel { Margin = new Thickness(0, 7, 0, 7), Spacing = 3 };

        var title = Ui.Text(step.Title, 13, step.Status == "Queued");

        body.Children.Add(title);

        if (index == progress.Completed)
        {
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

            row.Loaded += Reveal;

            if (step.Status == "Blocked")
            {
                body.Children.Add(Label(progress.Detail, Warning));
            }
        }

        return body;
    }

    private void AddNotice(TaskProgress progress)
    {
        string message = progress.Status;

        if (progress.Status == "Blocked")
        {
            message = "Blocked · " + progress.Detail;
        }

        var notice = Label(message, StatusBrush(progress));

        notice.Margin = new Thickness(30, 2, 0, 5);

        notice.Loaded += Reveal;

        window.PlanSteps.Children.Add(notice);
    }

    private void Reveal(object sender, RoutedEventArgs args)
    {
        var element = (FrameworkElement)sender;

        element.Loaded -= Reveal;

        double top = element.TransformToVisual(window.PlanSteps).TransformPoint(default).Y;

        double height = window.PlanScroll.ViewportHeight;

        if (top + element.ActualHeight > height)
        {
            double offset = Math.Min(top, top + element.ActualHeight - height);

            window.PlanScroll.ChangeView(null, offset, null, true);
        }
    }

    private Grid Marker(TaskStep step, int index, int total)
    {
        var host = new Grid { Width = 22, MinHeight = 32 };

        if (index > 0)
        {
            host.Children.Add(Connector(VerticalAlignment.Top));
        }

        if (index + 1 < total)
        {
            host.Children.Add(Connector(VerticalAlignment.Bottom));
        }

        if (step.Active && _layout.Motion)
        {
            host.Children.Add(new ProgressRing { Width = 19, Height = 19, IsActive = true, Foreground = Ui.Accent });

            return host;
        }

        var symbol = Ui.Text(Symbol(step, index), 12);

        symbol.Foreground = Tone(step);

        symbol.IsTextSelectionEnabled = false;

        symbol.HorizontalAlignment = HorizontalAlignment.Center;

        symbol.VerticalAlignment = VerticalAlignment.Center;

        var badge = new Border { Child = symbol, BorderBrush = Tone(step), BorderThickness = new Thickness(1) };

        badge.Width = badge.Height = 20;

        badge.CornerRadius = new CornerRadius(10);

        host.Children.Add(badge);

        return host;
    }

    private static Border Connector(VerticalAlignment alignment)
    {
        var line = new Border { Width = 1, Height = 6, Background = Ui.Line, VerticalAlignment = alignment };

        return line;
    }

    private static string Symbol(TaskStep step, int index)
    {
        string symbol = step.Status switch
        {
            "Done" => "✓",
            "Blocked" => "!",
            "Marked done" => "?",
            "Running" => "▶",
            _ => (index + 1).ToString()
        };

        return symbol;
    }

    private void FocusStrip(TaskProgress progress)
    {
        var row = Columns();

        row.Children.Add(Counter(progress));

        var body = new StackPanel { Spacing = 2 };

        body.Children.Add(Label(progress.Position, StatusBrush(progress)));

        var title = Ui.Text(progress.Title, 15);

        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

        body.Children.Add(title);

        if (progress.Detail.Length > 0)
        {
            body.Children.Add(Ui.Text(progress.Detail, 12, true));
        }

        Place(row, body, 1);

        window.PlanSteps.Children.Add(row);

        window.PlanSteps.Children.Add(Segments(progress));
    }

    private static Grid Counter(TaskProgress progress)
    {
        var counter = new Grid { Width = 52, Height = 52 };

        var ring = new ProgressRing
        {
            Width = 52,
            Height = 52,
            IsIndeterminate = false,
            IsActive = true,
            Maximum = progress.Steps.Length,
            Value = progress.Completed,
            Foreground = StatusBrush(progress)
        };

        counter.Children.Add(ring);

        var label = Ui.Text($"{progress.Completed}/{progress.Steps.Length}", 11);

        label.HorizontalAlignment = HorizontalAlignment.Center;

        label.VerticalAlignment = VerticalAlignment.Center;

        counter.Children.Add(label);

        return counter;
    }

    private Grid Segments(TaskProgress progress)
    {
        var grid = new Grid { ColumnSpacing = 4, Margin = new Thickness(0, 8, 0, 4) };

        foreach (var step in progress.Steps)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            var segment = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tone(step) };

            if (step.Status == "Queued")
            {
                segment.Background = Ui.Line;
            }

            if (step.Active && _layout.Motion)
            {
                // The native indicator has transparent gaps. Keep the accent on the moving fill only.
                segment.Background = Ui.Raised;

                segment.Child = new ProgressBar { IsIndeterminate = true, Foreground = Ui.Accent, Background = Ui.Raised };
            }

            Place(grid, segment, grid.ColumnDefinitions.Count - 1);
        }

        return grid;
    }

    private static Brush StatusBrush(TaskProgress progress)
    {
        if (progress.Unconfirmed || progress.Status == "Blocked" || progress.Status == "Waiting for approval")
        {
            return Warning;
        }

        return Ui.Accent;
    }

    private static Brush Warning => Ui.Brush("FFC277", "975110");

    private static Brush Tone(TaskStep step)
    {
        if (step.Waiting || step.Status == "Marked done")
        {
            return Warning;
        }

        if (step.Done)
        {
            var green = Ui.Brush("71D6AD", "107252");

            return green;
        }

        var color = step.Active ? Ui.Accent : Ui.Muted;

        return color;
    }

    private static TextBlock Label(string text, Brush foreground)
    {
        var label = Ui.Text(text, 12);

        label.Foreground = foreground;

        label.VerticalAlignment = VerticalAlignment.Center;

        return label;
    }

    private static Grid Columns()
    {
        var grid = new Grid { ColumnSpacing = 10 };

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.ColumnDefinitions.Add(new ColumnDefinition());

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        return grid;
    }

    private static void Place(Grid grid, FrameworkElement element, int column)
    {
        Grid.SetColumn(element, column);

        grid.Children.Add(element);
    }
}
