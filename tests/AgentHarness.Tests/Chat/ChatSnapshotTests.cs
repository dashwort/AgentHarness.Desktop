using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatSnapshotTests
{
    [Fact]
    public void PromptUsesTheOriginalAttachmentSnapshot()
    {
        var message = new ChatMessage(ChatRole.User, "Review", ["notes.txt"])
        {
            AttachmentContent = "original content"
        };

        Assert.Equal("Revieworiginal content", message.ToPrompt());
    }

    [Fact]
    public async Task OversizedSaveLeavesThePreviousConversationReadable()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(folder.FullName);

            var chat = await store.SaveAsync(ChatConversation.Create("Review", "workspace", "recorded"));

            var oversized = chat with
            {
                Messages = [new(ChatRole.User, new string('a', 16 * 1024 * 1024))]
            };

            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(oversized));

            Assert.Equal(chat.Revision, (await store.LoadAsync(chat.Id)).Revision);
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
