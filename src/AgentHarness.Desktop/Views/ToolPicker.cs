using AgentHarness.Workspace.ViewModels;
using AgentHarness.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop.Views;

internal sealed class ToolPicker(ToolPickerViewModel model, Action<string> report)
{
    private readonly TextBox _search = new() { PlaceholderText = "Search tools" };
    private readonly StackPanel _list = new() { Spacing = 2 };

    internal void Show(Button anchor)
    {
        var panel = new StackPanel { Spacing = 8, Width = 270 };

        panel.Children.Add(new TextBlock { Text = "Available tools", FontSize = 17 });

        if (model.Filter("").Any(tool => tool.Effect == ToolEffect.Command))
        {
            panel.Children.Add(new TextBlock
            {
                Text = "Commands can access files and the network.",
                TextWrapping = TextWrapping.Wrap
            });
        }

        panel.Children.Add(_search);

        panel.Children.Add(Actions());

        panel.Children.Add(new ScrollViewer { Content = _list, MaxHeight = 360 });

        _search.TextChanged += (_, _) => Refresh();

        Refresh();

        var flyout = new Flyout { Content = panel };

        flyout.ShowAt(anchor);
    }

    private StackPanel Actions()
    {
        var all = new Button { Content = "Select all" };

        all.Click += (_, _) => Save(model.SelectAll);

        var none = new Button { Content = "Clear" };

        none.Click += (_, _) => Save(model.Clear);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };

        actions.Children.Add(all);

        actions.Children.Add(none);

        return actions;
    }

    private void Refresh()
    {
        _list.Children.Clear();

        foreach (var tool in model.Filter(_search.Text))
        {
            _list.Children.Add(Checkbox(tool));
        }
    }

    private CheckBox Checkbox(Tool tool)
    {
        string label = char.ToUpperInvariant(tool.Name[0]) + tool.Name[1..].Replace('_', ' ');

        var check = new CheckBox { Content = label, IsChecked = model.Selected(tool.Name) };

        ToolTipService.SetToolTip(check, tool.Description);

        check.Click += (_, _) => Save(() => model.Set(tool.Name, check.IsChecked == true));

        return check;
    }

    private void Save(Action update)
    {
        try
        {
            update();
        }
        catch (Exception error)
        {
            report(error.Message);
        }

        Refresh();
    }
}
