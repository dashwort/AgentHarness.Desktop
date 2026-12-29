namespace AgentHarness.Desktop.Services;

internal static class DesktopPaths
{
    internal static (string Home, string Workspace) Resolve()
    {
        string? testRoot = Environment.GetEnvironmentVariable("AGENTHARNESS_STUDIO_TEST_ROOT");

        if (!string.IsNullOrWhiteSpace(testRoot))
        {
            if (!Path.IsPathFullyQualified(testRoot))
            {
                throw new ArgumentException("The test root must be an absolute path.");
            }

            var isolated = (Path.Combine(testRoot, "Studio"), Path.Combine(testRoot, "Workspace"));

            return isolated;
        }

        var home = AgentHarness.Adapters.Models.Providers.ProviderSettings.UserFolder;

        var workspace = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AgentHarness Workspace");

        var paths = (home, workspace);

        return paths;
    }
}
