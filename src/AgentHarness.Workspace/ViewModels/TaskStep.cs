namespace AgentHarness.Workspace.ViewModels;

internal sealed record TaskStep(string Title, string Status)
{
    internal bool Active => Status == "Running";

    internal bool Done => Status == "Done";

    internal bool Waiting => Status is "Blocked" or "Waiting for approval";
}
