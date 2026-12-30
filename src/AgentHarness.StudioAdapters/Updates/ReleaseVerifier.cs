using System.Security.Cryptography;
using System.Text.Json;

namespace AgentHarness.StudioAdapters.Updates;

internal sealed class ReleaseVerifier(byte[] publicKey)
{
    internal ReleaseInfo Read(byte[] bytes, byte[] signature, string channel)
    {
        using var signer = ECDsa.Create();

        signer.ImportSubjectPublicKeyInfo(publicKey, out _);

        if (!signer.VerifyData(bytes, signature, HashAlgorithmName.SHA256))
        {
            throw new InvalidDataException("Invalid release signature.");
        }

        var release = JsonSerializer.Deserialize<ReleaseInfo>(bytes) ?? throw new InvalidDataException();

        if (release.Channel != channel || release.Build <= 0 || release.Sha256?.Length != 64)
        {
            throw new InvalidDataException("Unexpected release metadata.");
        }

        return release;
    }

    internal static async Task VerifyAsync(Stream stream, ReleaseInfo release, CancellationToken token)
    {
        var hash = await SHA256.HashDataAsync(stream, token);

        if (Convert.ToHexString(hash) != release.Sha256)
        {
            throw new InvalidDataException("Installer verification failed.");
        }
    }
}
