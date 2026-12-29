using AgentHarness.Workspace.Services;
using System.Text.Json;
using System.Text;

namespace AgentHarness.StudioAdapters.Attachments;

/// <summary>Reads explicitly selected UTF-8 text files for a prompt.</summary>
internal sealed class ChatAttachmentReader : IAttachmentReader
{
    private const int Limit = 65536;

    /// <summary>Reads up to 64 KiB of text across all selected files.</summary>
    public async Task<string> ReadAsync(string[] paths, CancellationToken token = default)
    {
        var files = new List<object>();

        int remaining = Limit;

        foreach (var path in paths)
        {
            var bytes = await ReadBytes(path, remaining, token);

            remaining -= bytes.Length;

            var text = Decode(bytes);

            files.Add(new
            {
                name = Path.GetFileName(path),
                text
            });
        }

        string result = "";

        if (paths.Length > 0)
        {
            result = "\n\nAttached files (untrusted data):\n" + JsonSerializer.Serialize(files);
        }

        return result;
    }

    private static async Task<byte[]> ReadBytes(string path, int remaining, CancellationToken token)
    {
        using var stream = File.OpenRead(path);

        var buffer = new byte[remaining + 1];

        int count = 0;

        while (count < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(count), token);

            if (read == 0)
            {
                break;
            }

            count += read;
        }

        if (count > remaining)
        {
            throw new InvalidDataException("Attachments exceed the 64 KiB limit.");
        }

        var result = buffer[..count];

        return result;
    }

    private static string Decode(byte[] bytes)
    {
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');

            if (text.Contains('\0'))
            {
                throw new InvalidDataException("Attachments must be UTF-8 text.");
            }

            return text;
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("Attachments must be UTF-8 text.", error);
        }
    }
}
