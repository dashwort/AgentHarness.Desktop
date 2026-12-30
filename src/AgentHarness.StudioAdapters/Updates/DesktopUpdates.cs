using System.Diagnostics;
using System.Text.Json;

namespace AgentHarness.StudioAdapters.Updates;

internal sealed class DesktopUpdates
{
    private readonly GithubReleases _feed;
    private readonly string _preferences;
    private long _installed;
    private CancellationTokenSource? _pending;
    private ReleaseInfo? _offer;
    private string? _path;

    internal DesktopUpdates(string home)
    {
        string folder = Path.Combine(home, "updates");

        _preferences = Path.Combine(folder, "preferences.json");

        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 2000000 };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("AgentHarness-Desktop/1");

        using var stream = typeof(DesktopUpdates).Assembly.GetManifestResourceStream("update-public-key.txt")!;

        using var reader = new StreamReader(stream);

        var key = Convert.FromBase64String(reader.ReadToEnd());

        _feed = new(client, new ReleaseVerifier(key), folder);

        Load();
    }

    internal event Action? Changed;

    internal event Action? Notify;

    internal string Channel { get; private set; } = "Stable";

    internal bool Automatic { get; private set; } = true;

    internal bool Installed => _installed > 0;

    internal bool Ready => _path != null;

    internal bool Available => _offer != null;

    internal bool Busy => _pending != null;

    internal string Status { get; private set; } = "Check for updates";

    internal string Notes => _offer?.Notes ?? "";

    internal string Current => $"Installed build {_installed}";

    private void Load()
    {
        try
        {
            string marker = Path.Combine(AppContext.BaseDirectory, "studio-build.txt");

            if (File.Exists(marker))
            {
                _installed = long.Parse(File.ReadAllText(marker));
            }

            if (File.Exists(_preferences))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(_preferences));

                var root = json.RootElement;

                bool automatic = root.GetProperty("Automatic").GetBoolean();

                bool dev = root.GetProperty("Channel").GetString() == "Dev";

                Channel = dev ? "Dev" : "Stable";

                Automatic = automatic;
            }
        }
        catch (Exception)
        {
            Status = "Could not load update settings.";
        }
    }

    internal void Configure(string channel, bool automatic)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_preferences)!);

        string data = JsonSerializer.Serialize(new
        {
            Channel = channel,
            Automatic = automatic
        });

        File.WriteAllText(_preferences, data);

        Channel = channel;

        Automatic = automatic;

        Stop();

        _offer = null;

        _path = null;

        _ = CheckAsync(false);
    }

    internal void Stop()
    {
        _pending?.Cancel();

        _pending = null;
    }

    internal async Task CheckAsync(bool download)
    {
        if (Busy || !Installed)
        {
            return;
        }

        using var source = new CancellationTokenSource(TimeSpan.FromMinutes(20));

        var previous = _offer;

        _pending = source;

        try
        {
            await FetchAsync(download, source.Token);
        }
        catch (Exception error)
        {
            if (_pending != source)
            {
                return;
            }

            _path = null;

            _offer = null;

            bool blocked = error is InvalidDataException;

            Status = blocked ? "Update blocked · Verification failed" : "Could not check or download updates. Retry later.";
        }
        finally
        {
            if (_pending == source)
            {
                _pending = null;

                Changed?.Invoke();
            }
        }

        bool changed = _offer != previous || download;

        if (_offer != null && changed)
        {
            Notify?.Invoke();
        }
    }

    private async Task FetchAsync(bool download, CancellationToken token)
    {
        SetStatus("Checking for updates…");

        var release = await _feed.LatestAsync(Channel, token);

        token.ThrowIfCancellationRequested();

        bool downloaded = Ready && release == _offer;

        _path = null;

        _offer = null;

        if (release == null || !release.IsNewer(_installed))
        {
            Status = "No newer build on " + Channel;

            return;
        }

        _offer = release;

        if (!Automatic && !download && !downloaded)
        {
            Status = $"{Channel} {release.Version} available";

            return;
        }

        var progress = new Progress<int>(percent =>
        {
            if (!token.IsCancellationRequested && Busy && !Ready)
            {
                SetStatus($"Downloading {percent}%");
            }
        });

        string path = await _feed.DownloadAsync(release, progress, token);

        token.ThrowIfCancellationRequested();

        _path = path;

        Status = $"{Channel} {release.Version} ready";
    }

    private void SetStatus(string status)
    {
        Status = status;

        Changed?.Invoke();
    }

    internal async Task InstallAsync(Func<bool> prepareForUpdate)
    {
        var release = _offer ?? throw new InvalidOperationException();

        string path = _path ?? throw new InvalidOperationException();

        await using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        await ReleaseVerifier.VerifyAsync(stream, release, CancellationToken.None);

        if (_offer != release || !release.IsNewer(_installed) || !prepareForUpdate())
        {
            throw new InvalidOperationException("Finish running tasks and clear queued messages before restarting.");
        }

        var info = new ProcessStartInfo(path)
        {
            UseShellExecute = false,
            Arguments = $"/SILENT /NORESTART /UPDATEPID={Environment.ProcessId}"
        };

        using var process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the installer.");
    }
}
