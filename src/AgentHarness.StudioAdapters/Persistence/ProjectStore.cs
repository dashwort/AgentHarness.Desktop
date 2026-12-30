using AgentHarness.Workspace.Services;
using System.Text.Json;
using AgentHarness.Composition;
using AgentHarness.Chat.Models;

namespace AgentHarness.StudioAdapters.Persistence;

/// <summary>Stores project folders and their shared settings outside the projects.</summary>
internal sealed class ProjectStore(string root) : IProjectStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new ProfileConverter() }
    };

    private string FilePath => Path.Combine(root, "projects.json");

    /// <summary>Requires separate conversation storage and workspace folders.</summary>
    public void ValidateFolder(string folder)
    {
        WorkspacePaths.RequireSeparate(folder, root);
    }

    public bool Exists(string folder)
    {
        bool exists = Directory.Exists(folder);

        return exists;
    }

    /// <summary>Loads registered projects.</summary>
    public WorkspaceProject[] Load()
    {
        try
        {
            var projects = LoadCore(false);

            return projects;
        }
        catch (Exception error) when (IsInvalidSettings(error))
        {
            throw new InvalidDataException("Project settings could not be opened. The original file has been preserved.", error);
        }
    }

    private WorkspaceProject[] LoadCore(bool locked)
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
            if (!locked)
            {
                using var lease = LockSettings();

                var current = LoadCore(true);

                return current;
            }

            var migrated = LegacyProjects.Read(rootElement);

            RecoveryBackup.Create(FilePath);

            Save(migrated);

            return migrated;
        }

        if (rootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Unsupported project settings. Restore a compatible projects.json backup.");
        }

        if (!rootElement.TryGetProperty("Version", out var version) || version.GetInt32() != 3)
        {
            throw new InvalidDataException("Unsupported project settings. Restore a compatible projects.json backup.");
        }

        var entries = rootElement.GetProperty("Projects");

        foreach (var entry in entries.EnumerateArray())
        {
            ValidateEntry(entry);
        }

        var projects = entries.Deserialize<WorkspaceProject[]>(Json)
            ?? throw new InvalidDataException("The project list is invalid.");

        if (projects.Any(p => !Enum.IsDefined(p.Access)))
        {
            throw new InvalidDataException("Unknown project access. Restore a compatible settings backup.");
        }

        return projects;
    }

    /// <summary>Backs up unreadable settings before starting a new project list.</summary>
    public void ResetInvalidSettings()
    {
        using var lease = LockSettings();

        try
        {
            LoadCore(true);
        }
        catch (Exception error) when (IsInvalidSettings(error))
        {
            RecoveryBackup.Create(FilePath);

            Save([]);

            return;
        }

        throw new InvalidOperationException("Project settings are already readable. Reload them first.");
    }

    private static bool IsInvalidSettings(Exception error)
    {
        bool invalid = error switch
        {
            InvalidDataException or JsonException => true,
            KeyNotFoundException or InvalidOperationException => true,
            FormatException => true,
            _ => false
        };

        return invalid;
    }

    private static void ValidateEntry(JsonElement entry)
    {
        bool hasFolder = entry.TryGetProperty("Folder", out var folder) && folder.ValueKind == JsonValueKind.String;

        bool hasAccess = entry.TryGetProperty("Access", out var access) && IsNamedAccess(access);

        bool hasCommands = entry.TryGetProperty("CommandsEnabled", out var commands) && IsBoolean(commands);

        bool hasReview = entry.TryGetProperty("ReviewFiles", out var review) && IsBoolean(review);

        if (new[] { hasFolder, hasAccess, hasCommands, hasReview }.Any(valid => !valid))
        {
            throw new InvalidDataException("Incomplete project permissions. Restore the backup or select access in a new settings file.");
        }

        LegacyProjects.ValidateFolder(folder.GetString()!);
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

    /// <summary>Registers an existing folder, or returns its current project.</summary>
    public WorkspaceProject Add(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("Select an existing project folder.");
        }

        WorkspacePaths.RequireSeparate(full, root);

        using var lease = LockSettings();

        var projects = LoadCore(true);

        var existing = projects.FirstOrDefault(p => WorkspaceProject.SameFolder(p.Folder, full));

        if (existing != null)
        {
            return existing;
        }

        var project = new WorkspaceProject(full);

        Save([.. projects, project]);

        return project;
    }

    /// <summary>Updates an existing project's settings.</summary>
    public void Update(WorkspaceProject expected, WorkspaceProject project)
    {
        using var lease = LockSettings();

        var projects = LoadCore(true);

        int index = Array.FindIndex(projects, p => WorkspaceProject.SameFolder(p.Folder, project.Folder));

        if (index < 0 || !Enum.IsDefined(project.Access))
        {
            throw new ArgumentException("Unknown project or access mode.");
        }

        if (!WorkspaceProject.SameFolder(expected.Folder, project.Folder) || !expected.HasSamePermissions(projects[index]))
        {
            throw new InvalidOperationException("Project permissions changed. Review them before updating.");
        }

        var saved = projects[index];

        if (saved.DisplayName != expected.DisplayName || saved.Pinned != expected.Pinned || saved.Archived != expected.Archived)
        {
            throw new InvalidOperationException("Project details changed. Reload before updating.");
        }

        projects[index] = project;

        Save(projects);
    }

    /// <summary>Removes a project registration without deleting its folder.</summary>
    public void Remove(string folder)
    {
        using var lease = LockSettings();

        Save(LoadCore(true).Where(p => !WorkspaceProject.SameFolder(p.Folder, folder)).ToArray());
    }

    private FileStream LockSettings()
    {
        Directory.CreateDirectory(root);

        var lease = File.Open(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        return lease;
    }

    private void Save(WorkspaceProject[] projects)
    {

        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            string json = JsonSerializer.Serialize(new
            {
                Version = 3,
                Projects = projects
            }, Json);

            File.WriteAllText(temporary, json);

            File.Move(temporary, FilePath, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
