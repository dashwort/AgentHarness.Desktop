using System.Text.Json;
using System.Text;
using AgentHarness.Chat.ConversationState;

namespace AgentHarness.Chat.Persistence;

/// <summary>Stores local UI preferences separately from conversation history.</summary>
public sealed class ChatUiStateStore(string root)
{
    private const int MaxBytes = 2 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private string FilePath => Path.Combine(root, "ui-state.json");

    /// <summary>Loads the latest saved UI state, if present.</summary>
    public ChatUiState? Load()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        if (new FileInfo(FilePath).Length > MaxBytes)
        {
            throw new InvalidDataException("The UI state is too large.");
        }

        using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        using var reader = new StreamReader(stream);

        string json = reader.ReadToEnd();

        var state = JsonSerializer.Deserialize<ChatUiState>(json, Json);

        Validate(state);

        return state;
    }

    /// <summary>Replaces the saved state atomically.</summary>
    public void Save(ChatUiState state)
    {
        Validate(state);

        string json = JsonSerializer.Serialize(state, Json);

        if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
        {
            throw new InvalidDataException("The UI state is too large.");
        }

        Directory.CreateDirectory(root);

        string temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllText(temporary, json);

            Replace(temporary);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private void Replace(string temporary)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temporary, FilePath, true);

                return;
            }
            catch (IOException) when (attempt < 6)
            {
                Thread.Sleep(10 << attempt);
            }
            catch (UnauthorizedAccessException) when (attempt < 6)
            {
                Thread.Sleep(10 << attempt);
            }
        }
    }

    private static void Validate(ChatUiState? state)
    {
        if (state == null || state.SchemaVersion != 1 || state.Drafts == null)
        {
            throw new InvalidDataException("The UI state is invalid.");
        }

        if (state.Selected != null && !ValidId(state.Selected))
        {
            throw new InvalidDataException("The selected conversation is invalid.");
        }

        if (state.Drafts.Length > 1000 || !state.Drafts.All(ValidDraft))
        {
            throw new InvalidDataException("The saved drafts are invalid.");
        }

        if (state.Drafts.Select(draft => draft.Id).Distinct(StringComparer.Ordinal).Count() != state.Drafts.Length)
        {
            throw new InvalidDataException("The saved drafts contain duplicate conversations.");
        }
    }

    private static bool ValidDraft(ChatDraftSnapshot? draft)
    {
        if (draft == null || !ValidId(draft.Id) || draft.Text == null)
        {
            return false;
        }

        bool arrays = ValidStrings(draft.Files, 100) && ValidStrings(draft.Expanded, 2000);

        bool content = draft.Text.Length <= 131072 && (draft.AttachmentContent?.Length ?? 0) <= 1_048_576;

        bool valid = arrays && content;

        return valid;
    }

    private static bool ValidStrings(string[]? values, int maximum)
    {
        if (values == null)
        {
            return false;
        }

        bool valid = values.Length <= maximum && values.All(value => !string.IsNullOrWhiteSpace(value));

        return valid;
    }

    private static bool ValidId(string? id)
    {
        bool valid = Guid.TryParseExact(id, "N", out _);

        return valid;
    }
}
