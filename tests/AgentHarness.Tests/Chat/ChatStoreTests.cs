using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatStoreTests
{
    [Fact]
    public async Task SavesAndListsConversations()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            var chat = ChatConversation.Create("Review", directory.FullName, "recorded");

            await store.SaveAsync(chat);

            var loaded = await store.LoadAsync(chat.Id);

            var list = await store.ListAsync();

            Assert.Equal(chat.Id, loaded.Id);

            Assert.Equal("Review", Assert.Single(list).Title);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void BranchKeepsTheOriginalConversation()
    {
        var chat = ChatConversation.Create("Review", "workspace", "recorded") with
        {
            Messages = [new(ChatRole.User, "Question"), new(ChatRole.Assistant, "Answer")]
        };

        var branch = chat.BranchAt(0);

        Assert.NotEqual(chat.Id, branch.Id);

        Assert.Single(branch.Messages);

        Assert.Equal(2, chat.Messages.Length);
    }

    [Fact]
    public async Task RejectsPathsAsConversationIds()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            await Assert.ThrowsAsync<ArgumentException>(() => store.LoadAsync("../outside"));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
