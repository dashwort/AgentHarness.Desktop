using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Chat.Approval;
using AgentHarness.Core.Domain;
using AgentHarness.Desktop.Controls;
using AgentHarness.Desktop.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Views;

internal static class ApprovalView
{
    internal static UIElement Create(PendingApproval pending, Action decided)
    {
        var panel = new StackPanel { Spacing = 9 };

        panel.Children.Add(Ui.Text(DesktopText.Get("ApprovalRequired"), 17));

        panel.Children.Add(Ui.Text(DesktopText.Get("ReviewToolCall"), 13, true));

        panel.Children.Add(Ui.Text(pending.Call.Name, 14));

        if (pending.Call.Name == BuiltinToolNames.EditFile)
        {
            panel.Children.Add(Ui.Text("Review the file changes before approving.", 14));
        }

        AddPreview(panel, pending);

        AddArguments(panel, pending);

        AddButtons(panel, pending, decided);

        var box = Ui.Box(panel, Ui.Surface);

        box.BorderBrush = Ui.Brush("D7A449", "936400");

        return box;
    }

    private static void AddArguments(Panel panel, PendingApproval pending)
    {
        var args = new Expander
        {
            Header = DesktopText.Get("ExactToolArguments"),
            Content = Ui.Text(pending.Call.Arguments, 12),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (pending.Call.Name != BuiltinToolNames.RunCommand)
        {
            panel.Children.Add(args);
        }

    }

    private static void AddButtons(Panel panel, PendingApproval pending, Action decided)
    {
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };

        string approve = DesktopText.Get("ApproveOnce");

        if (pending.Call.Name == BuiltinToolNames.RunCommand)
        {
            approve = "Run once";
        }

        buttons.Children.Add(Ui.PrimaryButton(approve, () => Resolve(pending, true, decided)));

        buttons.Children.Add(Ui.Button(DesktopText.Get("Deny"), () => Resolve(pending, false, decided)));

        panel.Children.Add(buttons);
    }

    private static void AddPreview(Panel panel, PendingApproval pending)
    {
        if (!pending.Call.Valid())
        {
            return;
        }

        if (pending.Call.Name == BuiltinToolNames.RunCommand)
        {
            panel.Children.Add(new ScrollViewer
            {
                MaxHeight = 300,
                Content = Ui.Text(HostCommand.Preview(pending.Call), 14)
            });

            return;
        }

        string? path = pending.Call.Get("path");

        string? content = pending.Call.Get("content") ?? pending.Call.Get("new");

        if (path != null && content != null)
        {
            panel.Children.Add(MessageCard.DiffView(new(path, pending.Call.Get("old") ?? "", content)));
        }
    }

    private static void Resolve(PendingApproval pending, bool allowed, Action decided)
    {
        pending.TryResolve(allowed);

        decided();
    }
}
