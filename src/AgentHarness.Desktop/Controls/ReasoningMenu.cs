using AgentHarness.Chat.Models;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Controls;

internal sealed class ReasoningMenu : StackPanel
{
    internal ReasoningMenu(ChatModelOptions options, bool running, Action choose, Action<string?, ProgressDetail> save)
    {
        Width = 284;

        Spacing = 10;

        var model = Ui.Button("Choose model", choose);

        model.HorizontalAlignment = HorizontalAlignment.Stretch;

        model.IsEnabled = !running;

        Children.Add(model);

        string[] levels = ReasoningLevels.For(options);

        string? effort = options.Effort;

        var detail = options.Progress;

        AddScale("Reasoning effort", levels, options.SelectedEffort, value =>
        {
            effort = value;

            save(effort, detail);
        });

        if (running)
        {
            Children.Add(Ui.Text("Effort applies to the next message.", 12, true));
        }

        AddScale("Progress detail", Enum.GetNames<ProgressDetail>(), detail.ToString(), value =>
        {
            detail = Enum.Parse<ProgressDetail>(value);

            save(effort, detail);
        });
    }

    private void AddScale(string name, string[] values, string current, Action<string> select)
    {
        var caption = Ui.Text(name + "  ·  " + Label(current));

        Children.Add(caption);

        if (values.Length == 1)
        {
            return;
        }

        var slider = new Slider
        {
            Minimum = 0,
            Maximum = values.Length - 1,
            StepFrequency = 1,
            Value = Math.Max(0, Array.IndexOf(values, current)),
            IsThumbToolTipEnabled = false
        };

        AutomationProperties.SetName(slider, name);

        AutomationProperties.SetAutomationId(slider, name.Replace(" ", ""));

        slider.ValueChanged += (_, args) =>
        {
            string choice = values[(int)Math.Round(args.NewValue)];

            caption.Text = name + "  ·  " + Label(choice);

            select(choice);
        };

        Children.Add(slider);

        AddLabels(values);
    }

    private void AddLabels(string[] values)
    {
        var row = new Grid();

        foreach (string value in values)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition());

            var label = Ui.Text(Label(value), 11, true);

            label.HorizontalAlignment = HorizontalAlignment.Center;

            Grid.SetColumn(label, row.Children.Count);

            row.Children.Add(label);
        }

        Children.Add(row);
    }

    internal static string Label(string value)
    {
        if (value == "none")
        {
            return "Off";
        }

        if (value == "xhigh")
        {
            return "Extra high";
        }

        string label = char.ToUpperInvariant(value[0]) + value[1..];

        return label;
    }
}
