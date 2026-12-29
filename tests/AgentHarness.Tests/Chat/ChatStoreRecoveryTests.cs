using AgentHarness.Chat.Models;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatStoreRecoveryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RejectsInvalidNestedActivities(int variant)
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            ChatActivity activity = variant switch
            {
                0 => null!,
                1 => new(null!, "detail", DateTimeOffset.UtcNow),
                _ => new("tool", null!, DateTimeOffset.UtcNow)
            };

            var chat = ChatConversation.Create("Bad", "workspace", "recorded") with
            {
                Messages = [new(ChatRole.Assistant, "answer") { Activities = [activity] }]
            };

            await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveAsync(chat));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task ListsHealthyConversationsWhenAnotherFileIsCorrupt()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            await store.SaveAsync(ChatConversation.Create("Healthy", "workspace", "recorded"));

            await File.WriteAllTextAsync(Path.Combine(directory.FullName, Guid.NewGuid().ToString("N") + ".json"), "{");

            Assert.Single(await store.ListAsync());

            Assert.Single(store.Warnings);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task SkipsValidJsonWithAnInvalidConversationId()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            var file = Path.Combine(directory.FullName, Guid.NewGuid().ToString("N") + ".json");

            await File.WriteAllTextAsync(file, """{"id":"wrong","messages":[]}""");

            Assert.Empty(await store.ListAsync());

            Assert.Single(store.Warnings);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task RejectsStaleWrites()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(directory.FullName);

            var saved = await store.SaveAsync(ChatConversation.Create("First", "workspace", "recorded"));

            await store.SaveAsync(saved with
            {
                Title = "Second"
            });

            await Assert.ThrowsAsync<IOException>(() => store.SaveAsync(saved with { Title = "Stale" }));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void BranchCopiesAttachmentArrays()
    {
        var chat = ChatConversation.Create("Review", "workspace", "recorded") with
        {
            Messages = [new(ChatRole.User, "Question", ["file.txt"])]
        };

        var branch = chat.BranchAt(0);

        branch.Messages[0].Files![0] = "changed.txt";

        Assert.Equal("file.txt", chat.Messages[0].Files![0]);
    }

    [Fact]
    public async Task SkipsMalformedRecordsWithNullMessagesOrSettings()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var id = Guid.NewGuid().ToString("N");

            var path = Path.Combine(directory.FullName, id + ".json");

            await File.WriteAllTextAsync(path, $$"""{"id":"{{id}}","title":"Bad","workspace":"w","model":"recorded","messages":[null],"options":null}""");

            var store = new ChatStore(directory.FullName);

            Assert.Empty(await store.ListAsync());

            Assert.Single(store.Warnings);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
