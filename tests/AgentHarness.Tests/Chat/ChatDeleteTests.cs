using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatDeleteTests
{
    [Fact]
    public async Task DeleteRejectsStaleRevisionAndRemovesCurrentConversation()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(folder.FullName);

            var original = ChatConversation.Create("Review", "workspace", "recorded");

            var saved = await store.SaveAsync(original);

            await Assert.ThrowsAsync<IOException>(() => store.DeleteAsync(original));

            Assert.Single(await store.ListAsync());

            await store.DeleteAsync(saved);

            Assert.Empty(await store.ListAsync());
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
