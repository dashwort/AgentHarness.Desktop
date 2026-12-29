using Microsoft.UI.System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;
using Windows.UI;

namespace AgentHarness.Desktop.Controls;

internal static class Ui
{
    private static readonly UISettings SystemColors = new();

    internal static ThemeSettings? ThemeSettings
    {
        get; set;
    }

    internal static bool HighContrast => ThemeSettings?.HighContrast == true;

    internal static bool Light
    {
        get; set;
    }

    internal static Brush Brush(string dark, string light)
    {
        if (HighContrast)
        {
            var contrast = new SolidColorBrush(SystemColors.GetColorValue(UIColorType.Foreground));

            return contrast;
        }

        var color = Light ? light : dark;

        var value = Convert.ToUInt32(color, 16);

        var result = Color.FromArgb(255, (byte)(value >> 16), (byte)(value >> 8), (byte)value);

        var brush = new SolidColorBrush(result);

        return brush;
    }

    internal static Brush Ink => Brush("F1F2F5", "20242C");
    internal static Brush Muted => Brush("A7AFBD", "525C6C");
    internal static Brush Surface => SurfaceBrush("24272E", "FFFFFF");
    internal static Brush Raised => SurfaceBrush("2C3038", "E0E5EF");
    internal static Brush Line => Brush("373C46", "C9CFDB");
    internal static Brush Accent => Brush("94B9FF", "255DBD");
    internal static Brush Code => SurfaceBrush("191C22", "E8EBF1");

    private static Brush SurfaceBrush(string dark, string light)
    {
        if (HighContrast)
        {
            var contrast = new SolidColorBrush(SystemColors.GetColorValue(UIColorType.Background));

            return contrast;
        }

        var brush = Brush(dark, light);

        return brush;
    }

    internal static TextBlock Text(string text, double size = 14, bool muted = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            Foreground = muted ? Muted : Ink,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true
        };

        return block;
    }

    internal static Border Box(UIElement child, Brush background, double padding = 12)
    {
        var box = new Border
        {
            Background = background,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(padding),
            Child = child
        };

        return box;
    }

    internal static Button Button(string label, Action action)
    {
        var button = new Button { Content = label };

        button.Click += (_, _) => action();

        return button;
    }

    internal static Button ActionButton(string label, Action action)
    {
        var button = Button(label, action);

        button.Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["IconButtonStyle"];

        button.FontSize = 12;

        return button;
    }

    internal static Button PrimaryButton(string label, Action action)
    {
        var button = Button(label, action);

        button.Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["PrimaryButtonStyle"];

        return button;
    }

    internal static void Heading(Panel panel, string title)
    {
        var heading = Text(title, 12, true);

        heading.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;

        panel.Children.Add(heading);
    }
}
