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

    internal static TurnEvidence? From(State? state)
    {
        if (state == null)
        {
            return null;
        }

        var written = new HashSet<string>(StringComparer.Ordinal);

        var reread = new HashSet<string>(StringComparer.Ordinal);

        var sources = new List<string>();

        foreach (var item in state.Evidence)
        {
            if (item.Resource is not string path || item.Result != ToolResultCode.Success)
            {
                continue;
            }

            if (item.Effect == ToolEffect.Write)
            {
                written.Add(path);

                reread.Remove(path);
            }
            else if (item.Tool == BuiltinToolNames.ReadFile && item.Effect == ToolEffect.Inspect)
            {
                if (written.Contains(path))
                {
                    reread.Add(path);
                }
                else if (sources.Count < 6 && ValidSource(path) && !sources.Contains(path))
                {
                    sources.Add(path);
                }
            }
        }

        var summary = new TurnEvidence(state.CanResumeWithoutReview, state.Request.Requirements.IsEmpty, reread.Count, [.. sources]);

        return summary;
    }
}
