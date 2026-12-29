using System.Text.RegularExpressions;
using AgentHarness.Chat.Models;

namespace AgentHarness.Chat.Presentation;

/// <summary>Exports a conversation with common credential patterns removed.</summary>
public static class ChatExport
{
    private static readonly Regex QuotedCredentials = new("""(?i)(?:"(?:api[_-]?key|token|password|secret)"|'(?:api[_-]?key|token|password|secret)')\s*:\s*(?:"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|[^\s,;}]+)""", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    private static readonly Regex Credentials = new(@"(?i)\b(?:sk-[a-z0-9_-]{8,}|bearer\s+[a-z0-9._~+/-]+=*|(?:api[_-]?key|token|password|secret)\s*[:=]\s*[^\s,;]+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>Renders visible messages as Markdown and omits attachment snapshots.</summary>
    public static string Render(ChatConversation chat)
    {
        var sections = new List<string> { "# " + chat.Title };

        foreach (var message in chat.Messages)
        {
            string author = message.Role == ChatRole.User ? "You" : "AgentHarness";

            sections.Add("## " + author + "\n\n" + message.Text);

            if (!string.IsNullOrWhiteSpace(message.Summary))
            {
                sections.Add("### Reasoning summary\n\n" + message.Summary);
            }
        }

        var text = string.Join("\n\n", sections) + "\n";

        var quoted = QuotedCredentials.Replace(text, "[redacted]");

        var result = Credentials.Replace(quoted, "[redacted]");

        return result;
    }
}
