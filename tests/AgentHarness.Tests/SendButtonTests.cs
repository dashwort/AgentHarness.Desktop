using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests;

public sealed class SendButtonTests
{
    [Theory]
    [InlineData(false, false, false, "Send", false)]
    [InlineData(true, false, false, "Send", true)]
    [InlineData(false, true, false, "Stop", true)]
    [InlineData(true, true, true, "Stopping…", false)]
    public void ActiveRunsCanBeStoppedEvenIfTheProjectDisappears(bool project, bool running, bool stopping,
        string label, bool enabled)
    {
        var button = new SendButtonViewModel(project, running, stopping);

        Assert.Equal(label, button.Label);

        Assert.Equal(enabled, button.Enabled);
    }
}
