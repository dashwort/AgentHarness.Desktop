using AgentHarness.Chat.Presentation;
using AgentHarness.Domain;
using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatRecoveryTests
{
    [Fact]
    public void DefaultsToReadOnly()
    {
        Assert.Equal(Profile.ReadOnly, new ChatModelOptions().Access);
    }

    [Fact]
    public void MarksUnfinishedTurnsInterruptedWithoutChangingCompletedTurns()
    {
        var chat = ChatConversation.Create("Review", "workspace", "recorded") with
        {
            Messages =
            [
                new(ChatRole.Assistant, "done") { Status = "Completed" },
                new(ChatRole.Assistant, "partial") { Status = "Running" }
            ]
        };

        var recovered = chat.RecoverInterrupted();

        Assert.Equal("Completed", recovered.Messages[0].Status);

        Assert.StartsWith("Interrupted", recovered.Messages[1].Status);

        Assert.True(recovered.Messages[1].RequiresWorkspaceReview);

        Assert.Equal("partial", recovered.Messages[1].Text);

        Assert.Equal("Running", chat.Messages[1].Status);
    }

    [Fact]
    public void InterruptedOutputIsNeverSentBackAsAnAnswer()
    {
        var chat = ChatConversation.Create("Review", "workspace", "test") with
        {
            Messages = [new(ChatRole.Assistant, "unfinished content") { Status = "Running" }]
        };

        var message = Assert.Single(chat.RecoverInterrupted().Messages);

        Assert.DoesNotContain("unfinished content", ChatOutcome.ForHistory(message));
    }

    [Fact]
    public async Task MissingSchemaIsRejectedWithoutRewritingTheFile()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(folder.FullName);

            var chat = ChatConversation.Create("Review", "workspace", "test");

            string path = Path.Combine(folder.FullName, chat.Id + ".json");

            var json = System.Text.Json.JsonSerializer.Serialize(new
            {
                chat.Id,
                chat.Title,
                chat.Model,
                chat.Workspace,
                chat.Messages
            });

            await File.WriteAllTextAsync(path, json);

            await Assert.ThrowsAsync<InvalidDataException>(() => store.LoadAsync(chat.Id));

            Assert.Equal(json, await File.ReadAllTextAsync(path));
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task RejectsUnsupportedSchemas()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(folder.FullName);

            var chat = ChatConversation.Create("Review", "workspace", "recorded") with
            {
                SchemaVersion = 99
            };

            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(chat));
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
