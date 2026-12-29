using AgentHarness.Chat.Approval;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatApprovalTests
{
    [Fact]
    public async Task DeniesWhenNoViewIsListening()
    {
        var gate = new ApprovalGate();

        Assert.False(await gate.ConfirmAsync(new(BuiltinToolNames.WriteFile), default));
    }

    [Fact]
    public async Task ResolvesOnlyOnce()
    {
        var gate = new ApprovalGate();

        PendingApproval? pending = null;

        gate.Requested += item => pending = item;

        var result = gate.ConfirmAsync(new(BuiltinToolNames.WriteFile), default);

        Assert.NotNull(pending);

        Assert.True(pending.TryResolve(true));

        Assert.False(pending.TryResolve(false));

        Assert.True(await result);
    }

    [Fact]
    public async Task CancellationAfterApprovalStillDenies()
    {
        var gate = new ApprovalGate();

        using var cancellation = new CancellationTokenSource();

        gate.Requested += pending =>
        {
            pending.TryResolve(true);

            cancellation.Cancel();
        };

        Assert.False(await gate.ConfirmAsync(new(BuiltinToolNames.WriteFile), cancellation.Token));
    }

    [Fact]
    public async Task CancellationDeniesPendingAction()
    {
        var gate = new ApprovalGate();

        using var cancellation = new CancellationTokenSource();

        gate.Requested += _ => cancellation.Cancel();

        Assert.False(await gate.ConfirmAsync(new(BuiltinToolNames.WriteFile), cancellation.Token));
    }
}
