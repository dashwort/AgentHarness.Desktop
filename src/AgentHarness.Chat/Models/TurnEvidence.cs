using AgentHarness.Domain;

namespace AgentHarness.Chat.Models;

/// <summary>Summarizes runtime observations without retaining tool inputs or output bodies.</summary>
public sealed record TurnEvidence(bool CanResumeWithoutReview, bool NoChecks, int Readbacks, string[] Sources)
{
    private static bool ValidSource(string path)
    {
        bool valid = path.Length is > 0 and <= 120 && !path.Any(char.IsControl);

        return valid;
    }

    private static string NormalizePath(string resource)
    {
        var parts = resource.Replace(Path.DirectorySeparatorChar, '/').Split('/', StringSplitOptions.RemoveEmptyEntries);

        string path = string.Join('/', parts.Where(part => part != "."));

        return path;
    }

    internal static TurnEvidence? From(State? state)
    {
        if (state == null)
        {
            return null;
        }

        bool windows = OperatingSystem.IsWindows();

        var comparer = windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        var written = new HashSet<string>(comparer);

        var reread = new HashSet<string>(comparer);

        var sources = new List<string>();

        foreach (var item in state.Evidence)
        {
            if (item.Resource is not string resource || item.Result != ToolResultCode.Success)
            {
                continue;
            }

            bool read = item.Tool == BuiltinToolNames.ReadFile && item.Effect == ToolEffect.Inspect;

            if (!read && item.Effect != ToolEffect.Write)
            {
                continue;
            }

            string path = NormalizePath(resource);

            if (item.Effect == ToolEffect.Write)
            {
                written.Add(path);

                reread.Remove(path);
            }
            else if (written.Contains(path))
            {
                reread.Add(path);
            }
            else if (sources.Count < 6 && ValidSource(path) && !sources.Contains(path, comparer))
            {
                sources.Add(path);
            }
        }

        var summary = new TurnEvidence(state.CanResumeWithoutReview, state.Request.Requirements.IsEmpty, reread.Count, [.. sources]);

        return summary;
    }
}
