using AgentHarness.Domain;
using AgentHarness.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

class RunnerCounter : IToolSet
{
    public string Summary => "test";

    public int Count;
    public IReadOnlyList<Tool> Tools => [new("count", "count", Initial: true)];

    public ValueTask<Output> ExecuteAsync(Call call, CancellationToken token)
    {
        Count++;

        ValueTask<Output> returnValue = ValueTask.FromResult(new Output(Count.ToString()));

        return returnValue;
    }
}
