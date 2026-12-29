using AgentHarness.StudioAdapters.Hosting;
using AgentHarness.Chat.Approval;
using AgentHarness.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatApprovalTests
{
    [Fact]
    public async Task CannotApproveCommandWithoutVisibleCommandText()
    {
        var gate = new ApprovalGate();

        gate.Requested += pending => pending.TryResolve(true);

        Assert.False(await gate.ConfirmAsync(new(BuiltinToolNames.RunCommand), default));
    }

    [Fact]
    public async Task AdapterSuppliesTheExactEditToReview()
    {
        var gate = new ApprovalGate();

        gate.Requested += pending =>
        {
            Assert.NotNull(pending.Diff);

            Assert.Equal("old", pending.Diff.Old);

            Assert.Equal("edited", pending.Diff.New);

            Assert.Equal("notes.txt", pending.Diff.Path);

            pending.TryResolve(true);
        };

        var call = new Call("edit_file", """{"path":"notes.txt","old":"old","new":"edited"}""");

        Assert.True(await new ApprovalAdapter(gate).ConfirmAsync(call, default));
    }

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
