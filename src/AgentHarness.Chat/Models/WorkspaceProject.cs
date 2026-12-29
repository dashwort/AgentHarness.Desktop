using AgentHarness.Adapters.Security;
namespace AgentHarness.Chat.Models;

/// <summary>A folder and its shared chat settings.</summary>
public record WorkspaceProject(string Folder)
{
    /// <summary>Gets the project's approval mode.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(LegacyProfileConverter))]
    public Profile Access
    {
        get; init;
    } = Profile.Project;

    /// <summary>Gets whether Project can request native commands.</summary>
    public bool CommandsEnabled
    {
        get; init;
    } = true;

    /// <summary>Gets whether file changes require review.</summary>
    public bool ReviewFiles
    {
        get; init;
    }

    /// <summary>Gets enabled tool names, or null to enable all available tools.</summary>
    public string[]? EnabledTools
    {
        get; init;
    }
}
