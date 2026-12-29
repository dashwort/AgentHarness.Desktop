using System.Text.Json;
using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Models;

namespace AgentHarness.Chat.Persistence;

/// <summary>Stores project folders and their shared settings outside the projects.</summary>
public sealed class ProjectStore(string root)
{
    private string FilePath => Path.Combine(root, "projects.json");

    /// <summary>Loads registered projects.</summary>
    public WorkspaceProject[] Load()
    {
        if (!File.Exists(FilePath))
        {
            WorkspaceProject[] empty = [];

            return empty;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(FilePath));

        var rootElement = document.RootElement;

        if (rootElement.ValueKind == JsonValueKind.Array)
        {
            var legacy = ReadLegacy(rootElement);

            return legacy;
        }

        if (rootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Unsupported project settings. Restore a compatible projects.json backup.");
        }

        if (!rootElement.TryGetProperty("Version", out var version) || version.GetInt32() is not (2 or 3))
        {
            throw new InvalidDataException("Unsupported project settings. Restore a compatible projects.json backup.");
        }

        var entries = rootElement.GetProperty("Projects");

        foreach (var entry in entries.EnumerateArray())
        {
            ValidateEntry(entry, version.GetInt32());
        }

        var projects = entries.Deserialize<WorkspaceProject[]>()
            ?? throw new InvalidDataException("The project list is invalid.");

        if (projects.Any(p => !Enum.IsDefined(p.Access)))
        {
            throw new InvalidDataException("Unknown project access. Restore a compatible settings backup.");
        }

        if (version.GetInt32() == 2)
        {
            projects = projects.Select(project => project with
            {
                EnabledTools = TranslateTools(project.EnabledTools)
            }).ToArray();
        }

        return projects;
    }

    private static void ValidateEntry(JsonElement entry, int version)
    {
        bool hasFolder = entry.TryGetProperty("Folder", out var folder) && folder.ValueKind == JsonValueKind.String;

        bool hasAccess = entry.TryGetProperty("Access", out var access) && ValidAccess(access, version);

        bool hasCommands = entry.TryGetProperty("CommandsEnabled", out var commands) && IsBoolean(commands);

        bool hasReview = entry.TryGetProperty("ReviewFiles", out var review) && IsBoolean(review);

        if (new[] { hasFolder, hasAccess, hasCommands, hasReview }.Any(valid => !valid))
        {
            throw new InvalidDataException("Incomplete project permissions. Restore the backup or select access in a new settings file.");
        }
    }

    private static bool ValidAccess(JsonElement access, int version)
    {
        if (version == 2)
        {
            bool legacy = IsLegacyAccess(access);

            return legacy;
        }

        bool named = IsNamedAccess(access);

        return named;
    }

    private static bool IsLegacyAccess(JsonElement access)
    {
        if (access.ValueKind != JsonValueKind.Number || !access.TryGetInt32(out int number))
        {
            return false;
        }

        bool valid = number is >= 2 and <= 4;

        return valid;
    }

    private static bool IsNamedAccess(JsonElement access)
    {
        if (access.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        bool named = access.GetString() is "ReadOnly" or "Project" or "FullAccess";

        return named;
    }

    private static bool IsBoolean(JsonElement value)
    {
        bool boolean = value.ValueKind is JsonValueKind.True or JsonValueKind.False;

        return boolean;
    }

    private static WorkspaceProject[] ReadLegacy(JsonElement array)
    {
        var projects = new List<WorkspaceProject>();

        foreach (var entry in array.EnumerateArray())
        {
            if (!entry.TryGetProperty("Access", out var access))
            {
                throw new InvalidDataException("Legacy project access is missing. Select access again after restoring the file.");
            }

            int mode = DecodeAccess(access);

            string folder = entry.GetProperty("Folder").GetString()
                ?? throw new InvalidDataException("Invalid legacy project folder.");

            string[]? tools = null;

            if (entry.TryGetProperty("EnabledTools", out var selection))
            {
                tools = selection.Deserialize<string[]>();
            }

            var project = new WorkspaceProject(folder);

            Profile migrated = mode switch
            {
                0 or 1 or 4 => Profile.Project,
                2 => Profile.FullAccess,
                _ => Profile.ReadOnly
            };

            projects.Add(project with
            {
                Access = migrated,
                CommandsEnabled = mode is 2 or 4,
                ReviewFiles = mode == 0,
                EnabledTools = TranslateTools(tools)
            });
        }

        var result = projects.ToArray();

        return result;
    }

    private static int DecodeAccess(JsonElement access)
    {
        if (access.ValueKind == JsonValueKind.String)
        {
            int named = access.GetString() switch
            {
                "Ask" => 0,
                "Workspace" => 1,
                "Trusted" => 2,
                "ReadOnly" => 3,
                "Project" => 4,
                _ => throw new InvalidDataException("Unknown legacy access. Restore the file and select access again.")
            };

            return named;
        }

        if (access.ValueKind != JsonValueKind.Number || !access.TryGetInt32(out int value))
        {
            throw new InvalidDataException("Unknown legacy access. Restore the file and select access again.");
        }

        if (value is < 0 or > 4)
        {
            throw new InvalidDataException("Unknown legacy access. Restore the file and select access again.");
        }

        return value;
    }

    private static string[]? TranslateTools(string[]? tools)
    {
        if (tools == null)
        {
            return null;
        }

        var translated = tools.Select(name => name == "apply_patch" ? "edit_file" : name)
            .Distinct(StringComparer.Ordinal).ToArray();

        return translated;
    }

    /// <summary>Registers an existing folder, or returns its current project.</summary>
    public WorkspaceProject Add(string folder)
    {
        var project = Register(folder, false, false);

        return project;
    }

    /// <summary>Registers a folder without granting new host access.</summary>
    public WorkspaceProject AddLegacy(string folder, bool review)
    {
        var project = Register(folder, true, review);

        return project;
    }

    private WorkspaceProject Register(string folder, bool legacy, bool review)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("Select an existing project folder.");
        }

        Paths.RequireSeparate(full, root);

        var projects = Load();

        var existing = projects.FirstOrDefault(p => SameFolder(p.Folder, full));

        if (existing != null)
        {
            return existing;
        }

        var project = new WorkspaceProject(full);

        if (legacy)
        {
            project = project with
            {
                Access = review ? Profile.Project : Profile.ReadOnly,
                CommandsEnabled = false,
                ReviewFiles = review
            };
        }

        Save([.. projects, project]);

        return project;
    }

    /// <summary>Updates an existing project's settings.</summary>
    public void Update(WorkspaceProject project)
    {
        var projects = Load();

        int index = Array.FindIndex(projects, p => SameFolder(p.Folder, project.Folder));

        if (index < 0 || !Enum.IsDefined(project.Access))
        {
            throw new ArgumentException("Unknown project or access mode.");
        }

        projects[index] = project;

        Save(projects);
    }

    /// <summary>Removes a project registration without deleting its folder.</summary>
    public void Remove(string folder)
    {
        Save(Load().Where(p => !SameFolder(p.Folder, folder)).ToArray());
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

    private static bool IsLegacy(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return true;
        }

        bool legacy = root.TryGetProperty("Version", out var version) && version.GetInt32() == 2;

        return legacy;
    }

    private void Save(WorkspaceProject[] projects)
    {
        Directory.CreateDirectory(root);

        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            if (File.Exists(FilePath) && !File.Exists(FilePath + ".legacy.bak"))
            {
                using var original = JsonDocument.Parse(File.ReadAllText(FilePath));

                if (IsLegacy(original.RootElement))
                {
                    File.Copy(FilePath, FilePath + ".legacy.bak", overwrite: false);
                }
            }

            string json = JsonSerializer.Serialize(new
            {
                Version = 3,
                Projects = projects
            });

            File.WriteAllText(temporary, json);

            File.Move(temporary, FilePath, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
