namespace AgentHarness.StudioAdapters.Updates;

internal sealed record ReleaseInfo(long Build, string Channel, string Version, string Sha256, string Notes)
{
    internal bool IsNewer(long installed)
    {
        bool newer = Build > installed;

        return newer;
    }
}
