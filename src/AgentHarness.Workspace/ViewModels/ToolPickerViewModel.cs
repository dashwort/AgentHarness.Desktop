using AgentHarness.Domain;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ToolPickerViewModel(IReadOnlyList<Tool> tools, string[]? enabled, Action<string[]> save)
{
    private HashSet<string> _selected = (enabled ?? tools.Select(tool => tool.Name).ToArray()).ToHashSet(StringComparer.Ordinal);

    internal IEnumerable<Tool> Filter(string search)
    {
        var matches = tools.Where(tool => tool.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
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

        next.UnionWith(tools.Select(tool => tool.Name));

        Commit(next);
    }

    internal void Clear()
    {
        Commit(new HashSet<string>(StringComparer.Ordinal));
    }

    internal void Set(string name, bool enabled)
    {
        if (!tools.Any(tool => tool.Name == name))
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
        save([.. next]);

        _selected = next;
    }
}
