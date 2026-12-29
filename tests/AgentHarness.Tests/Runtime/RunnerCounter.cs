using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

class RunnerCounter : IToolRegistry, IToolExecutor
{
    public int Count;
    public bool Constant;
    public IReadOnlyList<Tool> Tools => [new("count", "count", Initial: true)];

    public ValueTask<Output> ExecuteAsync(Call call, CancellationToken token)
    {
        Count++;

        int value = Count;

        if (Count > 0 && Constant)
        {
            value = 1;
        }

        ValueTask<Output> returnValue = ValueTask.FromResult(new Output(value.ToString()));

        return returnValue;
    }
}
