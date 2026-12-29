using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.Workspace.Services;

namespace AgentHarness.Workspace.ViewModels;

internal static class ConversationLabels
{
    internal static string ModelName(ChatConversation chat, IProviderDirectory providers)
    {
        string name = chat.Options.Model;

        if (string.IsNullOrWhiteSpace(name) || !providers.Supports(chat.Options.Provider))
        {
            return "Choose model";
        }

        name = (chat.Options.Connection ?? chat.Options.Provider) + " · " + name;

        return name;
    }

    internal static string Title(string text, string[] files)
    {
        string title = text.Replace('\n', ' ').Trim();

        if (title.Length == 0 && files.Length > 0)
        {
            title = Path.GetFileName(files[0]);
        }

        if (title.Length > 50)
        {
            title = title[..50] + "…";
        }

        return title;
    }

    internal static string PermissionLabel(WorkspaceProject? project)
    {
        if (project == null)
        {
            return "No project";
        }

        if (project.Access == Profile.FullAccess)
        {
            return "Full access";
        }

        if (project.Access != Profile.Project)
        {
            string access = project.Access.ToString();

            return access;
        }

        string commands = project.CommandsEnabled ? "commands ask" : "commands off";

        string review = project.ReviewFiles ? "review edits" : "auto edits";

        string label = $"Project · {commands} · {review}";

        return label;
    }
}
