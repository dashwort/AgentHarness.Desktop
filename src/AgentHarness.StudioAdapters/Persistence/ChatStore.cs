using AgentHarness.Workspace.Services;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using AgentHarness.Chat.Models;

namespace AgentHarness.StudioAdapters.Persistence;

/// <summary>Stores conversations in a private directory using atomic file replacement.</summary>
internal sealed class ChatStore(string root) : IChatStore
{
    private const int MaxBytes = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        IgnoreReadOnlyProperties = true,
        Converters = { new ProfileConverter() }
    };

    private readonly List<string> _warnings = [];

    /// <summary>Gets files that could not be read during the most recent listing.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>Loads a conversation by its identifier.</summary>
    public Task<ChatConversation> LoadAsync(string id, CancellationToken token = default)
    {
        var task = LoadCoreAsync(id, false, token);

        return task;
    }

    private async Task<ChatConversation> LoadCoreAsync(string id, bool locked, CancellationToken token)
    {
        var path = FilePath(id);

        if (new FileInfo(path).Length > MaxBytes)
        {
            throw new InvalidDataException("The conversation is too large.");
        }

        string json;

        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096, true))
        using (var reader = new StreamReader(stream))
        {
            json = await reader.ReadToEndAsync(token);
        }

        string? migrated = MigrateLegacyAccess(json);

        var chat = JsonSerializer.Deserialize<ChatConversation>(migrated ?? json, Json)
            ?? throw new InvalidDataException("The conversation is empty.");

        if (chat.Id != id || !IsValid(chat))
        {
            throw new InvalidDataException("The conversation is invalid.");
        }

        if (migrated != null)
        {
            if (!locked)
            {
                using var lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

                if (await File.ReadAllTextAsync(path, token) != json)
                {
                    throw new IOException("The conversation changed during recovery. Reload it.");
                }

                RecoveryBackup.Replace(path, migrated);
            }
            else
            {
                RecoveryBackup.Replace(path, migrated);
            }
        }

        return chat;
    }

    private static string? MigrateLegacyAccess(string json)
    {
        using var document = JsonDocument.Parse(json);

        var root = document.RootElement;

        ValidateProperties(root);

        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("options", out var settingsElement))
        {
            ValidateProperties(settingsElement);
        }

        if (!TryGetLegacyAccess(root, out var access))
        {
            return null;
        }

        if (!access.TryGetInt32(out int value) || value is < 0 or > 2)
        {
            throw new InvalidDataException("Unknown legacy conversation access.");
        }

        var node = JsonNode.Parse(json)!;

        var settings = node["options"]!.AsObject();

        foreach (string name in settings.Select(property => property.Key).ToArray())
        {
            bool commands = name.Equals("commandsEnabled", StringComparison.OrdinalIgnoreCase);

            bool review = name.Equals("reviewFiles", StringComparison.OrdinalIgnoreCase);

            if (commands || review)
            {
                settings.Remove(name);
            }
        }

        settings["access"] = value == 0 ? "ReadOnly" : "Project";

        settings["commandsEnabled"] = false;

        settings["reviewFiles"] = true;

        string migrated = node.ToJsonString();

        return migrated;
    }

    private static void ValidateProperties(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in element.EnumerateObject())
        {
            if (!names.Add(property.Name))
            {
                throw new InvalidDataException("Ambiguous conversation properties.");
            }
        }
    }

    private static bool TryGetLegacyAccess(JsonElement root, out JsonElement access)
    {
        access = default;

        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version))
        {
            return false;
        }

        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema != 1)
        {
            return false;
        }

        if (!root.TryGetProperty("options", out var options) || options.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        bool found = options.TryGetProperty("access", out access) && access.ValueKind == JsonValueKind.Number;

        return found;
    }

    /// <summary>Lists saved conversations in most recent order, skipping unreadable files.</summary>
    public async Task<ChatConversation[]> ListAsync(CancellationToken token = default)
    {
        var chats = new List<ChatConversation>();

        _warnings.Clear();

        if (Directory.Exists(root))
        {
            foreach (var file in Directory.EnumerateFiles(root, "*.json"))
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    var chat = await LoadAsync(Path.GetFileNameWithoutExtension(file), token);

                    chats.Add(chat);
                }
                catch (Exception error) when (IsUnreadable(error))
                {
                    _warnings.Add(Path.GetFileName(file) + ": " + error.Message);
                }
            }
        }

        var result = chats.OrderByDescending(chat => chat.Updated).ToArray();

        return result;
    }

    /// <summary>Saves a conversation atomically and rejects stale revisions.</summary>
    public async Task<ChatConversation> SaveAsync(ChatConversation chat, CancellationToken token = default)
    {
        if (!IsValid(chat))
        {
            throw new InvalidDataException("The conversation is invalid or its schema is not supported.");
        }

        var path = FilePath(chat.Id);

        Directory.CreateDirectory(root);

        using var lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        long revision = 0;

        if (File.Exists(path))
        {
            var previous = await LoadCoreAsync(chat.Id, true, token);

            revision = previous.Revision;
        }

        if (revision != chat.Revision)
        {
            throw new IOException("The conversation changed in another window. Reload it before saving.");
        }

        var saved = chat with
        {
            Revision = revision + 1,
            Updated = DateTimeOffset.UtcNow
        };

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            var json = JsonSerializer.Serialize(saved, Json);

            if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
            {
                throw new InvalidDataException("The conversation is too large to save.");
            }

            await File.WriteAllTextAsync(temporary, json, token);

            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }

        return saved;
    }

    /// <summary>Deletes a conversation only if its revision still matches.</summary>
    public async Task DeleteAsync(ChatConversation chat, CancellationToken token = default)
    {
        var path = FilePath(chat.Id);

        using var lease = File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        var previous = await LoadCoreAsync(chat.Id, true, token);

        if (previous.Revision != chat.Revision)
        {
            throw new IOException("The conversation changed in another window. Reload it before deleting.");
        }

        File.Delete(path);
    }

    private static bool IsValid(ChatConversation chat)
    {
        if (chat.SchemaVersion != 1 || chat.Messages == null || chat.Options == null)
        {
            return false;
        }

        bool selection = !string.IsNullOrWhiteSpace(chat.Model) || chat.Messages.Length == 0;

        bool metadata = !string.IsNullOrWhiteSpace(chat.Title) && !string.IsNullOrWhiteSpace(chat.Workspace) && selection;

        bool messages = chat.Messages.All(IsValidMessage);

        bool valid = metadata && messages;

        return valid;
    }

    private static bool IsValidMessage(ChatMessage? message)
    {
        if (message == null)
        {
            return false;
        }

        bool content = message.Text != null && message.Activities != null;

        bool activities = content && message.Activities!.All(IsValidActivity);

        bool valid = content && activities;

        return valid;
    }

    private static bool IsValidActivity(ChatActivity? activity)
    {
        if (activity == null)
        {
            return false;
        }

        bool valid = !string.IsNullOrWhiteSpace(activity.Kind) && activity.Detail != null;

        return valid;
    }

    private static bool IsUnreadable(Exception error)
    {
        bool fileError = error is IOException or InvalidDataException;

        bool formatError = error is JsonException or ArgumentException;

        bool accessError = error is UnauthorizedAccessException;

        bool unreadable = fileError || formatError || accessError;

        return unreadable;
    }

    private string FilePath(string id)
    {
        if (!Guid.TryParseExact(id, "N", out _))
        {
            throw new ArgumentException("Invalid conversation ID.", nameof(id));
        }

        var path = Path.Combine(root, id + ".json");

        return path;
    }
}
