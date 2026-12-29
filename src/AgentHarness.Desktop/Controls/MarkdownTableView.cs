using AgentHarness.Chat.Presentation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Controls;

internal static class MarkdownTableView
{
    internal static bool IsTable(string[] lines, int index)
    {
        if (index + 1 >= lines.Length || !lines[index].Contains('|'))
        {
            return false;
        }

        var header = ChatMarkdown.TableRow(lines[index]);

        var separator = ChatMarkdown.TableRow(lines[index + 1]);

        bool valid = header.Length is >= 2 and <= 20 && header.Length == separator.Length;

        bool table = valid && ChatMarkdown.IsTableSeparator(lines[index + 1]);

        return table;
    }

    internal static UIElement Render(string[] lines, ref int index)
    {
        var header = ChatMarkdown.TableRow(lines[index]);

        var grid = new Grid();

        for (int column = 0; column < header.Length; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        AddRow(grid, header, 0, true);

        int row = 1;

        index++;

        while (index + 1 < lines.Length && row < 200)
        {
            var cells = ChatMarkdown.TableRow(lines[index + 1]);

            if (cells.Length != header.Length)
            {
                break;
            }

            index++;

            AddRow(grid, cells, row++, false);
        }

        var box = Ui.Box(grid, Ui.Surface, 2);

        return box;
    }

    private static void AddRow(Grid grid, string[] cells, int row, bool header)
    {
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int column = 0; column < cells.Length; column++)
        {
            var text = MarkdownView.Inline(cells[column], 14, header);

            var cell = new Border
            {
                BorderBrush = Ui.Line,
                BorderThickness = new Thickness(0, 0, 1, 1),
                Padding = new Thickness(8, 6, 8, 6),
                Child = text
            };

            if (header)
            {
                cell.Background = Ui.Raised;
            }

            Grid.SetRow(cell, row);

            Grid.SetColumn(cell, column);

            grid.Children.Add(cell);
        }
    }
}
