using AgentHarness.StudioAdapters.Updates;
using AgentHarness.Workspace.ViewModels;
using AgentHarness.Workspace.Models;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace AgentHarness.Tests;

public sealed class DesktopUpdateTests
{
    [Fact]
    public async Task ReusesOnlyAnIntactInstallerAndRetainsOneBuild()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var bytes = "installer"u8.ToArray();

            var release = new ReleaseInfo(45, "Dev", "0.6", Convert.ToHexString(SHA256.HashData(bytes)), "Notes");

            using var client = new HttpClient(new Offline());

            var feed = new GithubReleases(client, new ReleaseVerifier([]), directory.FullName);

            var path = Path.Combine(directory.FullName, "Studio-45.exe");

            var old = Path.Combine(directory.FullName, "Studio-44.exe");

            File.WriteAllBytes(old, bytes);

            File.WriteAllBytes(path, bytes);

            Assert.Equal(path, await feed.DownloadAsync(release, new Progress<int>(), default));

            Assert.False(File.Exists(old));

            File.WriteAllText(path, "changed");

            await Assert.ThrowsAsync<HttpRequestException>(() => feed.DownloadAsync(release, new Progress<int>(), default));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public void VerifyRejectsAlteredContentAndCrossChannelReplays()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        var hash = Convert.ToHexString(SHA256.HashData("installer"u8));

        var build = new ReleaseInfo(45, "Stable", "0.6.45", hash, "Fixed a bug.");

        var bytes = JsonSerializer.SerializeToUtf8Bytes(build);

        var signature = key.SignData(bytes, HashAlgorithmName.SHA256);

        var verifier = new ReleaseVerifier(key.ExportSubjectPublicKeyInfo());

        Assert.Equal(build, verifier.Read(bytes, signature, "Stable"));

        Assert.Throws<InvalidDataException>(() => verifier.Read(bytes, signature, "Dev"));

        Assert.False(build.IsNewer(45));

        Assert.False(build.IsNewer(46));

        Assert.True(build.IsNewer(44));

        bytes[4] ^= 1;

        Assert.Throws<InvalidDataException>(() => verifier.Read(bytes, signature, "Stable"));
    }

    [Fact]
    public async Task NewConnectionNeedsSuccessfulDiscoveryAndSelection()
    {
        var model = new SettingsViewModel(new(), new TestConnectionSettings(), true);

        model.Select(new());

        Assert.False(model.CanSave("local"));

        await model.RefreshAsync();

        Assert.True(model.CanSave("local"));

        Assert.False(model.CanSave("not returned"));

        model.Invalidate();

        Assert.False(model.CanSave("local"));
    }
}
