using AgentHarness.Adapters.Security;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Persistence;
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

        Assert.Equal("partial", recovered.Messages[1].Text);

        Assert.Equal("Running", chat.Messages[1].Status);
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
