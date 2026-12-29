using AgentHarness.Desktop.Controllers;
using AgentHarness.Core.Domain;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace AgentHarness.Desktop;

internal sealed class ToolPicker
{
    private readonly WorkspaceController _workspace;
    private readonly IReadOnlyList<Tool> _tools;
    private readonly HashSet<string> _selected;
    private readonly TextBox _search = new() { PlaceholderText = "Search tools" };
    private readonly StackPanel _list = new() { Spacing = 2 };

    internal ToolPicker(WorkspaceController workspace)
    {
        _workspace = workspace;

        _tools = workspace.AvailableTools();

        _selected = workspace.CurrentProject?.EnabledTools?.ToHashSet(StringComparer.Ordinal)
            ?? _tools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
    }

    internal void Show(Button anchor)
    {
        var panel = new StackPanel { Spacing = 8, Width = 270 };

        panel.Children.Add(new TextBlock { Text = "Project tools", FontSize = 17 });

        panel.Children.Add(new TextBlock
        {
            Text = "Tool selections limit convenience tools. An approved or full-access host shell can still access files and the network.",
            TextWrapping = TextWrapping.Wrap
        });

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

        all.Click += (_, _) =>
        {
            _selected.UnionWith(_tools.Select(t => t.Name));

            Save();
        };

        var none = new Button { Content = "Clear" };

        none.Click += (_, _) =>
        {
            _selected.Clear();

            Save();
        };

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };

        actions.Children.Add(all);

        actions.Children.Add(none);

        return actions;
    }

    private void Refresh()
    {
        _list.Children.Clear();

        foreach (var tool in _tools.Where(t => (t.Name + " " + t.Description)
            .Contains(_search.Text, StringComparison.OrdinalIgnoreCase)))
        {
            _list.Children.Add(Checkbox(tool));
        }
    }

    private CheckBox Checkbox(Tool tool)
    {
        var check = new CheckBox { Content = tool.Name, IsChecked = _selected.Contains(tool.Name) };

        ToolTipService.SetToolTip(check, tool.Description);

        check.Click += (_, _) =>
        {
            if (check.IsChecked == true)
            {
                _selected.Add(tool.Name);
            }
            else
            {
                _selected.Remove(tool.Name);
            }

            _workspace.SetTools(_selected);
        };

        return check;
    }

    private void Save()
    {
        _workspace.SetTools(_selected);

        Refresh();
    }
}
