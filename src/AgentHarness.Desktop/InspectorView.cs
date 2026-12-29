using AgentHarness.Chat.Models;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using AgentHarness.Desktop.Services;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop;

/// <summary>Displays the selected conversation's runtime information.</summary>
public sealed partial class InspectorView : UserControl
{
    private ChatMessage? _message;
    private ChatModelOptions _options = new();
    private int _tab;

    /// <summary>Initializes the inspector.</summary>
    public InspectorView()
    {
        StartupLog.Mark("Inspector InitializeComponent start");

        InitializeComponent();

        StartupLog.Mark("Inspector InitializeComponent end");

        Render();

        StartupLog.Mark("Inspector rendered");
    }

    internal void Show(ChatMessage? message, ChatModelOptions options)
    {
        if (SameDetails(message, options))
        {
            return;
        }

        _message = message;

        _options = options;

        Render();
    }

    private void Overview_Click(object sender, RoutedEventArgs e)
    {
        _tab = 0;

        Render();
    }

    private void Events_Click(object sender, RoutedEventArgs e)
    {
        _tab = 1;

        Render();
    }

    private void Usage_Click(object sender, RoutedEventArgs e)
    {
        _tab = 2;

        Render();
    }

    private void Render()
    {
        Details.Children.Clear();

        OverviewButton.Opacity = _tab == 0 ? 1 : 0.65;

        EventsButton.Opacity = _tab == 1 ? 1 : 0.65;

        UsageButton.Opacity = _tab == 2 ? 1 : 0.65;

        switch (_tab)
        {
            case 0:
                Overview();

                break;
            case 1:
                Events();

                break;
            default:
                Usage();

                break;
        }
    }

    internal void RefreshTheme()
    {
        Render();
    }

    private bool SameDetails(ChatMessage? message, ChatModelOptions options)
    {
        if (_options != options)
        {
            return false;
        }

        if (_message == null || message == null)
        {
            bool bothEmpty = _message == message;

            return bothEmpty;
        }

        bool same = (_message.Context, _message.Metrics, _message.Summary, _message.Status) ==
            (message.Context, message.Metrics, message.Summary, message.Status);

        bool activitiesMatch = _message.Activities.SequenceEqual(message.Activities);

        bool result = same && activitiesMatch;

        return result;
    }

    private void Overview()
    {
        Ui.Heading(Details, DesktopText.Get("ContextWindowHeading"));

        var context = _message?.Context;

        var panel = new StackPanel { Spacing = 8 };

        string value = DesktopText.Get("NoRequestYet");

        if (context != null)
        {
            value = $"{context.EstimatedTokens:N0} / {context.Window:N0} tokens";
        }

        panel.Children.Add(Ui.Text(value));

        panel.Children.Add(new ProgressBar
        {
            Maximum = context?.Window ?? _options.Window,
            Value = context?.EstimatedTokens ?? 0
        });

        panel.Children.Add(Ui.Text(DesktopText.Get("LatestRequestEstimate"), 11, true));

        Details.Children.Add(Ui.Box(panel, Ui.Surface));

        Ui.Heading(Details, DesktopText.Get("CurrentRunHeading"));

        Details.Children.Add(RunCard());

        Ui.Heading(Details, DesktopText.Get("ReasoningSummaryHeading"));

        string summary = _message?.Summary ?? DesktopText.Get("NoReasoningSummary");

        Details.Children.Add(Ui.Box(Ui.Text(summary, 13, true), Ui.Surface));

        Ui.Heading(Details, DesktopText.Get("RecentEventsHeading"));

        RecentEvents();
    }

    private Border RunCard()
    {
        var panel = new StackPanel { Spacing = 7 };

        panel.Children.Add(Row(DesktopText.Get("Status"), _message?.Status ?? DesktopText.Get("Ready")));

        panel.Children.Add(Row(DesktopText.Get("Model"), _options.Model));

        panel.Children.Add(Row(DesktopText.Get("Provider"), _options.Provider));

        string reasoning = ReasoningMenu.Label(_options.SelectedEffort);

        panel.Children.Add(Row(DesktopText.Get("Reasoning"), reasoning));

        var box = Ui.Box(panel, Ui.Surface);

        return box;
    }

    private void RecentEvents()
    {
        var events = _message?.Activities ?? [];

        if (events.Length == 0)
        {
            Details.Children.Add(Ui.Text(DesktopText.Get("NoEventsYet"), 12, true));

            return;
        }

        var panel = new StackPanel { Spacing = 6 };

        foreach (var item in events.TakeLast(3))
        {
            panel.Children.Add(Ui.Text(item.Detail.Length > 0 ? item.Detail : item.Kind, 12, true));
        }

        Details.Children.Add(Ui.Box(panel, Ui.Surface));
    }

    private static Grid Row(string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        grid.Children.Add(Ui.Text(label, 12, true));

        var text = Ui.Text(value, 12);

        text.TextAlignment = Microsoft.UI.Xaml.TextAlignment.Right;

        Grid.SetColumn(text, 1);

        grid.Children.Add(text);

        return grid;
    }

    private void Events()
    {
        Ui.Heading(Details, DesktopText.Get("ExecutionTimelineHeading"));

        var activities = _message?.Activities ?? [];

        if (activities.Length == 0)
        {
            Details.Children.Add(Ui.Text(DesktopText.Get("NoEventsYet"), 13, true));

            return;
        }

        foreach (var activity in activities.Reverse())
        {
            var panel = new StackPanel { Spacing = 4 };

            panel.Children.Add(Ui.Text(activity.Kind, 14));

            panel.Children.Add(Ui.Text(activity.At.ToLocalTime().ToString("T"), 11, true));

            panel.Children.Add(Ui.Text(activity.Detail, 12, true));

            Details.Children.Add(Ui.Box(panel, Ui.Surface));
        }
    }

    private void Usage()
    {
        var metrics = _message?.Metrics;

        Ui.Heading(Details, DesktopText.Get("ResourceUsageHeading"));

        Details.Children.Add(Card(DesktopText.Get("InputTokens"), Count(metrics?.InputTokens)));

        Details.Children.Add(Card(DesktopText.Get("OutputTokens"), Count(metrics?.OutputTokens)));

        Details.Children.Add(Card(DesktopText.Get("ModelCalls"), Count(metrics?.ModelCalls)));

        Details.Children.Add(Card(DesktopText.Get("ToolActions"), Count(metrics?.Actions)));

        Details.Children.Add(Card(DesktopText.Get("Retries"), Count(metrics?.Retries)));

        Details.Children.Add(Card(DesktopText.Get("Denials"), Count(metrics?.Denials)));

        string cost = metrics?.Cost?.ToString("C4") ?? DesktopText.Get("Unavailable");

        Details.Children.Add(Card(DesktopText.Get("EstimatedCost"), cost));

        Details.Children.Add(Ui.Text(DesktopText.Get("UsageEstimateNotice"), 11, true));
    }

    private static string Count(int? count)
    {
        var result = count?.ToString("N0") ?? "—";

        return result;
    }

    private static Border Card(string label, string value)
    {
        var panel = new StackPanel { Spacing = 4 };

        panel.Children.Add(Ui.Text(label, 11, true));

        panel.Children.Add(Ui.Text(value, 14));

        var box = Ui.Box(panel, Ui.Surface);

        return box;
    }
}
