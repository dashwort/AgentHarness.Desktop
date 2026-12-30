using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using System.Text.Json;

namespace AgentHarness.StudioAdapters.Persistence;

/// <summary>Recognizes the old unversioned project list.</summary>
internal static class LegacyProjects
{
    internal static WorkspaceProject[] Read(JsonElement root)
    {
        var projects = new List<WorkspaceProject>();

        foreach (var entry in root.EnumerateArray())
        {
            var project = ReadProject(entry);

            if (projects.Any(previous => WorkspaceProject.SameFolder(previous.Folder, project.Folder)))
            {
                throw Invalid();
            }

            projects.Add(project);
        }

        var result = projects.ToArray();

        return result;
    }

    private static WorkspaceProject ReadProject(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            throw Invalid();
        }

        var names = entry.EnumerateObject().Select(property => property.Name).ToArray();

        if (names.Distinct().Count() != names.Length || names.Any(name => name is not ("Folder" or "Access" or "EnabledTools")))
        {
            throw Invalid();
        }

        if (!entry.TryGetProperty("Folder", out var folder) || folder.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(folder.GetString()))
        {
            throw Invalid();
        }

        ValidateFolder(folder.GetString()!);

        int value = ReadAccess(entry);

        var project = new WorkspaceProject(folder.GetString()!)
        {
            Access = value == 0 ? Profile.ReadOnly : Profile.Project,
            CommandsEnabled = false,
            ReviewFiles = true,
            EnabledTools = ReadTools(entry)
        };

        return project;
    }

    internal static void ValidateFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw Invalid();
        }

        try
        {
            Path.GetFullPath(folder);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw Invalid();
        }
    }

    private static int ReadAccess(JsonElement entry)
    {
        if (!entry.TryGetProperty("Access", out var access) || access.ValueKind != JsonValueKind.Number)
        {
            throw Invalid();
        }

        if (!access.TryGetInt32(out int value) || value is < 0 or > 2)
        {
            throw Invalid();
        }

        return value;
    }

    private static string[]? ReadTools(JsonElement entry)
    {
        if (!entry.TryGetProperty("EnabledTools", out var enabled) || enabled.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (enabled.ValueKind != JsonValueKind.Array || enabled.EnumerateArray().Any(tool => tool.ValueKind != JsonValueKind.String))
        {
            throw Invalid();
        }

        var tools = enabled.EnumerateArray().Select(tool => tool.GetString()!)
            .Select(name => name == "apply_patch" ? "edit_file" : name)
            .Distinct(StringComparer.Ordinal).ToArray();

        return tools;
    }

    private static InvalidDataException Invalid()
    {
        var error = new InvalidDataException("Unsupported legacy project settings. The original file has been preserved.");

        return error;
    }
}
