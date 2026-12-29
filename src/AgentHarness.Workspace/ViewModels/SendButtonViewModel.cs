namespace AgentHarness.Workspace.ViewModels;

internal sealed record SendButtonViewModel(bool HasProject, bool Running, bool Stopping)
{
    private bool Available => Running || HasProject;

    internal bool Enabled => !Stopping && Available;

    internal string Label => Stopping ? "Stopping…" : ActionLabel;

    private string ActionLabel => Running ? "Stop" : "Send";

    internal string AccessibleName => Running ? "Stop generation" : "Send message";
}
