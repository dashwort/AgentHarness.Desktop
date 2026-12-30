namespace AgentHarness.StudioAdapters.Persistence;

/// <summary>Preserves the exact original before replacing a settings file.</summary>
internal static class RecoveryBackup
{
    internal static void Create(string path)
    {
        string backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";

        File.Copy(path, backup, false);
    }

    internal static void Replace(string path, string content)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            File.WriteAllText(temporary, content);

            Create(path);

            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
