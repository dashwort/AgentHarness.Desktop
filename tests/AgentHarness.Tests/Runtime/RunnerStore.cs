using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

class RunnerStore : ISessionStore
{
    public State? State;

    public ValueTask<IAsyncDisposable> LeaseAsync(string id, CancellationToken token)
    {
        // The in-memory test store needs no file lock.
        var lease = ValueTask.FromResult<IAsyncDisposable>(new MemoryStream());

        return lease;
    }

    public ValueTask<State?> LoadAsync(string id, CancellationToken token)
    {
        ValueTask<State?> returnValue = ValueTask.FromResult(State);

        return returnValue;
    }

    public ValueTask SaveAsync(State state, CancellationToken token)
    {
        State = state;

        return ValueTask.CompletedTask;
    }
}
