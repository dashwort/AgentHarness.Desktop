using AgentHarness.StudioAdapters.Attachments;
using AgentHarness.StudioAdapters.Persistence;
using AgentHarness.Chat.ConversationState;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatUiStateTests
{
    [Fact]
    public void SavesSelectionAndDraftsAtomically()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatUiStateStore(directory.FullName);

            string id = Guid.NewGuid().ToString("N");

            var state = new ChatUiState(id, [new(id, "unfinished", ["file.txt"], "snapshot", null, 42, ["0:Run activity"])]);

            store.Save(state);

            var restored = store.Load();

            Assert.Equal(id, restored!.Selected);

            Assert.Equal("unfinished", Assert.Single(restored.Drafts).Text);

            Assert.Equal("snapshot", restored.Drafts[0].AttachmentContent);

            Assert.Equal(42, restored.Drafts[0].ScrollOffset);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void InvalidStateDoesNotReplaceThePreviousFile()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatUiStateStore(directory.FullName);

            var valid = new ChatUiState(null, []);

            store.Save(valid);

            Assert.Throws<InvalidDataException>(() => store.Save(new ChatUiState("../bad", [])));

            Assert.Null(store.Load()!.Selected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void RejectsInvalidDraftContents()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatUiStateStore(directory.FullName);

            string id = Guid.NewGuid().ToString("N");

            var draft = new ChatDraftSnapshot(id, "text", [null!], null, null, null, []);

            Assert.Throws<InvalidDataException>(() => store.Save(new(id, [draft])));

            Assert.Null(store.Load());
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task RestoresEscapedAttachmentSnapshots()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            string file = Path.Combine(directory.FullName, "input.txt");

            await File.WriteAllTextAsync(file, new string('<', 60000));

            string snapshot = await new ChatAttachmentReader().ReadAsync([file]);

            var store = new ChatUiStateStore(directory.FullName);

            string id = Guid.NewGuid().ToString("N");

            store.Save(new(id, [new(id, "edit", [file], snapshot, null, null, [])]));

            Assert.Equal(snapshot, store.Load()!.Drafts[0].AttachmentContent);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task ConcurrentReadersAndWritersKeepAValidState()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatUiStateStore(directory.FullName);

            string id = Guid.NewGuid().ToString("N");

            store.Save(new(id, []));

            var tasks = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
            {
                var local = new ChatUiStateStore(directory.FullName);

                for (int index = 0; index < 50; index++)
                {
                    if (worker < 2)
                    {
                        local.Save(new(id, []));
                    }
                    else
                    {
                        Assert.Equal(id, local.Load()!.Selected);
                    }
                }
            }));

            await Task.WhenAll(tasks);
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
