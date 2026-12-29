using System.Text.RegularExpressions;
using System.Text;

namespace AgentHarness.Chat.Presentation;

/// <summary>Parses the supported Markdown table and code features as plain text.</summary>
public static class ChatMarkdown
{
    private static readonly HashSet<string> Languages = new(StringComparer.OrdinalIgnoreCase)
    {
        "csharp", "cs", "c#", "python", "py", "javascript", "js", "typescript", "ts", "json", "powershell", "ps1", "bash", "shell", "sh"
    };

    private static readonly HashSet<string> HashLanguages = new(StringComparer.OrdinalIgnoreCase)
    {
        "python", "py", "powershell", "ps1", "bash", "shell", "sh"
    };

    private static readonly Regex CodePattern = new("""(?<comment>//[^\r\n]*)|(?<string>"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\x60(?:\\.|[^\x60\\])*\x60)|(?<number>\b\d+(?:\.\d+)?\b)|(?<keyword>\b(?:var|let|const|return|if|else|for|while|class|new|public|private|static|async|await|using|namespace|def|import|from|in|is|None|True|False|true|false|null|function|export|interface|type|try|catch|throw|param)\b)""", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static readonly Regex HashCodePattern = new("""(?<comment>\x23[^\r\n]*)|(?<string>"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*')|(?<number>\b\d+(?:\.\d+)?\b)|(?<keyword>\b(?:var|let|const|return|if|else|for|while|class|new|public|private|static|async|await|using|namespace|def|import|from|in|is|None|True|False|true|false|null|function|export|interface|type|try|catch|throw|param)\b)""", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static readonly Regex SeparatorPattern = new(@"^:?-{3,}:?$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>Splits a table row while preserving escaped pipes and inline code.</summary>
    public static string[] TableRow(string line)
    {
        string source = line.Trim();

        var cells = SplitCells(source);

        if (source.StartsWith('|') && cells.Count > 1)
        {
            cells.RemoveAt(0);
        }

        if (source.EndsWith('|') && cells.Count > 1 && cells[^1].Length == 0)
        {
            cells.RemoveAt(cells.Count - 1);
        }

        var result = cells.ToArray();

        return result;
    }

    private static List<string> SplitCells(string source)
    {
        var cells = new List<string>();

        var cell = new StringBuilder();

        int codeTicks = 0;

        for (int index = 0; index < source.Length; index++)
        {
            char ch = source[index];

            if (codeTicks == 0 && TryEscape(source, ref index, cell))
            {
                continue;
            }

            if (ch == '\x60')
            {
                int ticks = TickCount(source, index);

                codeTicks = UpdateTicks(source, index, ticks, codeTicks);

                cell.Append(source.AsSpan(index, ticks));

                index += ticks - 1;

                continue;
            }

            if (ch == '|' && codeTicks == 0)
            {
                cells.Add(cell.ToString().Trim());

                cell.Clear();

                continue;
            }

            cell.Append(ch);
        }

        cells.Add(cell.ToString().Trim());

        return cells;
    }

    private static bool TryEscape(string source, ref int index, StringBuilder cell)
    {
        if (source[index] != '\\' || index + 1 >= source.Length)
        {
            return false;
        }

        char next = source[index + 1];

        if (next != '\\' && next != '|')
        {
            return false;
        }

        cell.Append(next);

        index++;

        return true;
    }

    private static int TickCount(string source, int index)
    {
        int count = 0;

        while (index + count < source.Length && source[index + count] == '\x60')
        {
            count++;
        }

        return count;
    }

    private static int UpdateTicks(string source, int index, int ticks, int current)
    {
        if (current == ticks)
        {
            return 0;
        }

        if (current != 0)
        {
            return current;
        }

        for (int next = index + ticks; next < source.Length; next++)
        {
            if (source[next] != '\x60')
            {
                continue;
            }

            int count = TickCount(source, next);

            if (count == ticks)
            {
                return ticks;
            }

            next += count - 1;
        }

        return current;
    }

    /// <summary>Checks whether a row is a Markdown table separator.</summary>
    public static bool IsTableSeparator(string line)
    {
        var cells = TableRow(line);

        bool valid = cells.Length >= 2 && cells.All(cell => SeparatorPattern.IsMatch(cell));

        return valid;
    }

    /// <summary>Splits supported code into display tokens without changing its text.</summary>
    public static (string Text, string Kind)[] CodeTokens(string text, string language)
    {
        if (!SupportedLanguage(language))
        {
            (string Text, string Kind)[] plain = [(text, "plain")];

            return plain;
        }

        var tokens = new List<(string Text, string Kind)>();

        int offset = 0;

        foreach (Match match in Pattern(language).Matches(text))
        {
            if (match.Index > offset)

            {
                tokens.Add((text[offset..match.Index], "plain"));
            }

            tokens.Add((match.Value, TokenKind(match)));

            offset = match.Index + match.Length;
        }

        if (offset < text.Length)

        {
            tokens.Add((text[offset..], "plain"));
        }

        var result = tokens.ToArray();

        return result;
    }

    private static bool SupportedLanguage(string language)
    {
        string name = language.Trim().ToLowerInvariant().Split(' ', '\t')[0];

        bool supported = Languages.Contains(name);

        return supported;
    }

    private static Regex Pattern(string language)
    {
        string name = language.Trim().Split(' ', '\t')[0];

        if (HashLanguages.Contains(name))
        {
            var hashPattern = HashCodePattern;

            return hashPattern;
        }

        var pattern = CodePattern;

        return pattern;
    }

    private static string TokenKind(Match match)
    {
        foreach (string kind in new[] { "comment", "string", "number", "keyword" })
        {
            if (match.Groups[kind].Success)
            {
                return kind;
            }
        }

        return "plain";
    }
}
