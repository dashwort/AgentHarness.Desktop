using System.Net;
using System.Text.Json;

namespace AgentHarness.StudioAdapters.Updates;

internal sealed class GithubReleases(HttpClient client, ReleaseVerifier verifier, string folder)
{
    private const string Repository = "dashwort/AgentHarness.Desktop";
    private const string Api = "https://api.github.com/repos/" + Repository + "/releases";
    private const string Assets = "https://github.com/" + Repository + "/releases/download/";
    private const long MaxSize = 600L * 1024 * 1024;

    internal async Task<ReleaseInfo?> LatestAsync(string channel, CancellationToken token)
    {
        bool stable = channel == "Stable";

        string url = Api + (stable ? "/latest" : "?per_page=30");

        using var response = await client.GetAsync(url, token);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(token);

        using var json = JsonDocument.Parse(bytes);

        string? tag = Tag(json.RootElement, stable);

        if (tag == null)
        {
            return null;
        }

        string prefix = Assets + tag + "/update.json";

        var metadata = await client.GetByteArrayAsync(prefix, token);

        var signature = await client.GetByteArrayAsync(prefix + ".sig", token);

        var release = verifier.Read(metadata, signature, channel);

        if (tag != BuildTag(release))
        {
            throw new InvalidDataException("Release tag does not match signed build.");
        }

        return release;
    }

    private static string BuildTag(ReleaseInfo release)
    {
        string tag = $"studio-{release.Channel.ToLowerInvariant()}-{release.Build}";

        return tag;
    }

    private static string? Tag(JsonElement root, bool stable)
    {
        if (stable)
        {
            string? name = root.GetProperty("tag_name").GetString();

            if (name?.StartsWith("studio-stable-", StringComparison.Ordinal) == true)
            {
                return name;
            }

            return null;
        }

        var builds = root.EnumerateArray().Select(item => item.GetProperty("tag_name").GetString());

        var latest = builds.Where(name => name?.StartsWith("studio-dev-", StringComparison.Ordinal) == true)
            .OrderByDescending(name => BuildNumber(name!)).FirstOrDefault();

        return latest;
    }

    private static long BuildNumber(string name)
    {
        long.TryParse(name[11..], out long id);

        return id;
    }

    internal async Task<string> DownloadAsync(ReleaseInfo release, IProgress<int> progress, CancellationToken token)
    {
        Directory.CreateDirectory(folder);

        string path = Path.Combine(folder, $"Studio-{release.Build}.exe");

        string temp = path + "." + Guid.NewGuid().ToString("N") + ".part";

        try
        {
            await TransferAsync(release, temp, progress, token);

            File.Move(temp, path, true);

            return path;
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private async Task TransferAsync(ReleaseInfo release, string temp, IProgress<int> progress, CancellationToken token)
    {
        string url = Assets + BuildTag(release) + "/AgentHarness-Setup.exe";

        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);

        response.EnsureSuccessStatusCode();

        var length = response.Content.Headers.ContentLength;

        await using var input = await response.Content.ReadAsStreamAsync(token);

        await using var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true);

        byte[] buffer = new byte[81920];

        int count;

        int previous = -1;

        while ((count = await input.ReadAsync(buffer, token)) != 0)
        {
            if (file.Position + count > MaxSize)
            {
                throw new InvalidDataException("Installer too large.");
            }

            await file.WriteAsync(buffer.AsMemory(0, count), token);

            int percent = 0;

            if (length > 0)
            {
                percent = (int)(file.Position * 100 / length);
            }

            if (previous != percent)
            {
                progress.Report(percent);

                previous = percent;
            }
        }

        file.Position = 0;

        await ReleaseVerifier.VerifyAsync(file, release, token);
    }
}
