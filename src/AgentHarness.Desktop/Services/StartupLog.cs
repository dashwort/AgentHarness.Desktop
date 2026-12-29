using System.Diagnostics;

namespace AgentHarness.Desktop.Services;

internal static class StartupLog
{
    internal static void Mark(string step)
    {
        if (Environment.GetEnvironmentVariable("AGENTHARNESS_STARTUP_TRACE") != "1")
        {
            return;
        }

        try
        {
            var path = Path.Combine(Path.GetTempPath(), "AgentHarness-Studio-startup.log");

            File.AppendAllText(path, DateTimeOffset.Now + " " + step + Environment.NewLine);
        }
        catch (Exception error)
        {
            Debug.WriteLine(error);
        }
    }

    internal static void Write(Exception error)
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "AgentHarness-Studio-startup.log");

            File.AppendAllText(path, DateTimeOffset.Now + Environment.NewLine + error + Environment.NewLine);
        }
        catch (Exception loggingError)
        {
            Debug.WriteLine(loggingError);
        }
    }
}
