using System.Text.RegularExpressions;
using AgentHarness.Chat.Presentation;
using AgentHarness.Desktop.Services;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;

namespace AgentHarness.Desktop.Controls;

internal static class MarkdownView
{
    private static readonly Regex InlinePattern = new(@"(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\(https?://[^\s)]+\))", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    internal static void Render(Panel target, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');

        var paragraph = new List<string>();

        var code = new List<string>();

        string? language = null;

        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index];

            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                FlushText(target, paragraph);

                if (language == null)
                {
                    language = line.Trim()[3..];

                    continue;
                }

                target.Children.Add(CodeBlock(language, string.Join("\n", code)));

                code.Clear();

                language = null;

                continue;
            }

            if (language != null)
            {
                code.Add(line);

                continue;
            }

            if (TryTable(target, lines, ref index, paragraph))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushText(target, paragraph);

                continue;
            }

            if (line.StartsWith('#'))
            {
                FlushText(target, paragraph);

                target.Children.Add(Inline(line.TrimStart('#', ' '), 18, true));

                continue;
            }

            paragraph.Add(NormalizeBullet(line));
        }

        FinishRender(target, paragraph, language, code);
    }

    private static void FinishRender(Panel target, List<string> paragraph, string? language, List<string> code)
    {
        FlushText(target, paragraph);

        if (language != null)
        {
            target.Children.Add(CodeBlock(language, string.Join("\n", code)));
        }
    }

    private static bool TryTable(Panel target, string[] lines, ref int index, List<string> paragraph)
    {
        if (!MarkdownTableView.IsTable(lines, index))
        {
            return false;
        }

        FlushText(target, paragraph);

        target.Children.Add(MarkdownTableView.Render(lines, ref index));

        return true;
    }

    private static string NormalizeBullet(string line)
    {
        string result = line;

        if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
        {
            result = "• " + line[2..];
        }

        return result;
    }

    private static void FlushText(Panel target, List<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        target.Children.Add(Inline(string.Join("\n", lines), 15));

        lines.Clear();
    }

    internal static RichTextBlock Inline(string text, double size, bool bold = false)
    {
        var paragraph = new Paragraph();

        int offset = 0;

        foreach (Match match in InlinePattern.Matches(text))
        {
            paragraph.Inlines.Add(new Run { Text = text[offset..match.Index] });

            paragraph.Inlines.Add(Format(match.Value));

            offset = match.Index + match.Length;
        }

        paragraph.Inlines.Add(new Run { Text = text[offset..] });

        var block = new RichTextBlock
        {
            FontSize = size,
            Foreground = Ui.Ink,
            IsTextSelectionEnabled = true,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };

        block.Blocks.Add(paragraph);

        return block;
    }

    private static Inline Format(string value)
    {
        if (value.StartsWith("**", StringComparison.Ordinal))
        {
            var bold = new Run { Text = value[2..^2], FontWeight = FontWeights.SemiBold };

            return bold;
        }

        if (value.StartsWith('`'))
        {
            var code = new Run { Text = value[1..^1], FontFamily = new FontFamily("Consolas") };

            return code;
        }

        int split = value.IndexOf("](", StringComparison.Ordinal);

        var link = new Hyperlink { NavigateUri = new Uri(value[(split + 2)..^1]) };

        link.Inlines.Add(new Run { Text = value[1..split] });

        return link;
    }

    internal static Border CodeBlock(string language, string content)
    {
        var panel = new StackPanel { Spacing = 8 };

        var header = new Grid();

        string label = language;

        if (string.IsNullOrEmpty(language))
        {
            label = "Code";
        }

        header.Children.Add(Ui.Text(label, 12, true));

        var copy = Ui.Button("Copy", () => ClipboardActions.Copy(content));

        copy.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Right;

        header.Children.Add(copy);

        panel.Children.Add(header);

        panel.Children.Add(CodeText(language, content));

        var box = Ui.Box(panel, Ui.Code, 10);

        return box;
    }

    private static UIElement CodeText(string language, string content)
    {
        var paragraph = new Paragraph();

        string syntax = content.Length > 100000 ? "" : language;

        foreach (var token in ChatMarkdown.CodeTokens(content, syntax))
        {
            paragraph.Inlines.Add(new Run { Text = token.Text, Foreground = TokenBrush(token.Kind) });
        }

        var text = new RichTextBlock
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 13,
            TextWrapping = TextWrapping.NoWrap,
            IsTextSelectionEnabled = true
        };

        text.Blocks.Add(paragraph);

        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Enabled,
            Content = text
        };

        return scroll;
    }

    private static Brush TokenBrush(string kind)
    {
        Brush brush = kind switch
        {
            "keyword" => Ui.Brush("C5A5FF", "7041A6"),
            "string" => Ui.Brush("9CD9AE", "286B37"),
            "number" => Ui.Brush("F3C47D", "855200"),
            "comment" => Ui.Muted,
            _ => Ui.Ink
        };

        return brush;
    }
}
