using AgentHarness.StudioAdapters.Attachments;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatAttachmentTests
{
    [Fact]
    public async Task ReadsSelectedTextAndIncludesItsName()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var path = Path.Combine(folder.FullName, "notes.txt");

            await File.WriteAllTextAsync(path, "hello");

            var result = await new ChatAttachmentReader().ReadAsync([path]);

            Assert.Contains("notes.txt", result);

            Assert.Contains("hello", result);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task RejectsBinaryAndOversizedAttachments()
    {
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var path = Path.Combine(folder.FullName, "file");

            await File.WriteAllBytesAsync(path, [0, 1, 2]);

            await Assert.ThrowsAsync<InvalidDataException>(() => new ChatAttachmentReader().ReadAsync([path]));

            await File.WriteAllTextAsync(path, new string('a', 65537));

            await Assert.ThrowsAsync<InvalidDataException>(() => new ChatAttachmentReader().ReadAsync([path]));
        }
        finally
        {
            folder.Delete(true);
        }
    }
}
