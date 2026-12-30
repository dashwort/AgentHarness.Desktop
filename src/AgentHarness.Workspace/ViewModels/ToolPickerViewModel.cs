using AgentHarness.Domain;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ToolPickerViewModel
{
    private readonly IReadOnlyList<Tool> _tools;
    private readonly Action<string[]> _save;
    private HashSet<string> _selected;

    internal ToolPickerViewModel(IReadOnlyList<Tool> tools, string[]? enabled, Action<string[]> save,
        Profile access = Profile.ReadOnly, bool commands = false)
    {
        bool approved = access == Profile.Project && commands;

        bool allowCommands = access == Profile.FullAccess || approved;

        _tools = tools.Where(tool => tool.Effect switch
        {
            ToolEffect.Command => allowCommands,
            ToolEffect.Write => access != Profile.ReadOnly,
            _ => true
        }).ToArray();

        _save = save;

        _selected = (enabled ?? _tools.Select(tool => tool.Name).ToArray()).ToHashSet(StringComparer.Ordinal);
    }

    internal IEnumerable<Tool> Filter(string search)
    {
        var matches = _tools.Where(tool => tool.Name.Contains(search.Replace(' ', '_'), StringComparison.OrdinalIgnoreCase)
            || tool.Description.Contains(search, StringComparison.OrdinalIgnoreCase));

        return matches;
    }

    internal bool Selected(string name)
    {
        bool selected = _selected.Contains(name);

        return selected;
    }

    internal void SelectAll()
    {
        var next = new HashSet<string>(_selected, StringComparer.Ordinal);

        next.UnionWith(_tools.Select(tool => tool.Name));

        Commit(next);
    }

    internal void Clear()
    {
        Commit(new HashSet<string>(StringComparer.Ordinal));
    }

    internal void Set(string name, bool enabled)
    {
        if (!_tools.Any(tool => tool.Name == name))
        {
            throw new ArgumentException("Unknown tool.", nameof(name));
        }

        var next = new HashSet<string>(_selected, StringComparer.Ordinal);

        if (enabled)
        {
            next.Add(name);
        }
        else
        {
            next.Remove(name);
        }

        Commit(next);
    }

    private void Commit(HashSet<string> next)
    {
        _save([.. next]);

        _selected = next;
    }
}
