namespace AgentHarness.Chat.Models;

/// <summary>A single conversation path and its workspace settings.</summary>
public record ChatConversation(string Id, string Title, string Workspace, string Model, ChatMessage[] Messages)
{
    /// <summary>Gets the conversation storage schema version.</summary>
    public int SchemaVersion
    {
        get;
        init;
    }

    /// <summary>Gets the model configuration for this conversation.</summary>
    public ChatModelOptions Options { get; init; } = new();

    /// <summary>Gets the time of the last change.</summary>
    public DateTimeOffset Updated { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Gets the storage revision used to detect conflicting writes.</summary>
    public long Revision
    {
        get; init;
    }

    /// <summary>Marks unfinished runs for review after an unexpected shutdown.</summary>
    public ChatConversation RecoverInterrupted()
    {
        if (!Messages.Any(message => message.Status == "Running"))
        {
            return this;
        }

        var messages = Messages.Select(RecoverMessage).ToArray();

        var recovered = this with
        {
            Messages = messages
        };

        return recovered;
    }

    private static ChatMessage RecoverMessage(ChatMessage message)
    {
        if (message.Status != "Running")
        {
            return message;
        }

        var recovered = message with
        {
            Status = ChatMessage.Interrupted,
            RequiresWorkspaceReview = true
        };

        return recovered;
    }

    /// <summary>Creates an empty conversation.</summary>
    public static ChatConversation Create(string title, string workspace, string model)
    {
        var conversation = new ChatConversation(Guid.NewGuid().ToString("N"), title, workspace, model, [])
        {
            SchemaVersion = 1
        };

        return conversation;
    }

    /// <summary>Creates an independent conversation through the selected message.</summary>
    public ChatConversation BranchAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Messages.Length);

        var branch = Create(Title + " · branch", Workspace, Model) with
        {
            Options = Options,
            Messages = Messages.Take(index + 1).Select(message => message with
            {
                Files = message.Files?.ToArray(),
                SessionId = null,
                CanResume = false,
                SessionRevision = null,
                PendingOperationId = null
            }).ToArray()
        };

        return branch;
    }
}
