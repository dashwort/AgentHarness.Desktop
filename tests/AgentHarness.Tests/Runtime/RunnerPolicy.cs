using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Runtime;

class RunnerPolicy : IPermissionPolicy
{
    public string Summary => "test";

    public ValueTask<bool> AllowAsync(Call call, CancellationToken token)
    {
        ValueTask<bool> returnValue = ValueTask.FromResult(true);

        return returnValue;
    }
}
