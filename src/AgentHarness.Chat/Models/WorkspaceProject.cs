using AgentHarness.Domain;
namespace AgentHarness.Chat.Models;

/// <summary>A folder and its shared chat settings.</summary>
public record WorkspaceProject(string Folder)
{
    /// <summary>Optional label independent of the folder name.</summary>
    public string? DisplayName
    {
        get; init;
    }

    /// <summary>Shows the project before other folders.</summary>
    public bool Pinned
    {
        get; init;
    }

    /// <summary>Hides a project without removing conversations.</summary>
    public bool Archived
    {
        get; init;
    }

    /// <summary>Gets the project's approval mode.</summary>
    public Profile Access
    {
        get; init;
    } = Profile.Project;

    /// <summary>Gets whether Project can request native commands.</summary>
    public bool CommandsEnabled
    {
        get; init;
    } = true;

    /// <summary>Gets whether file changes require review.</summary>
    public bool ReviewFiles
    {
        get; init;
    }

    /// <summary>Gets enabled tool names, or null to enable all available tools.</summary>
    public string[]? EnabledTools
    {
        get; init;
    }

    /// <summary>Compares all project permissions, including explicit tool selection.</summary>
    public bool HasSamePermissions(WorkspaceProject? other)
    {
        if (other == null || Access != other.Access || CommandsEnabled != other.CommandsEnabled)
        {
            return false;
        }

        if (ReviewFiles != other.ReviewFiles)
        {
            return false;
        }

        if (EnabledTools == null || other.EnabledTools == null)
        {
            bool bothDefault = EnabledTools == other.EnabledTools;

            return bothDefault;
        }

        bool same = EnabledTools.SequenceEqual(other.EnabledTools);

        return same;
    }

    /// <summary>Compares paths using the platform's path casing rules.</summary>
    public static bool SameFolder(string first, string second)
    {
        var comparison = StringComparison.Ordinal;

        if (OperatingSystem.IsWindows())
        {
            comparison = StringComparison.OrdinalIgnoreCase;
        }

        bool same = Path.TrimEndingDirectorySeparator(Path.GetFullPath(first))
            .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)), comparison);

        return same;
    }
}
