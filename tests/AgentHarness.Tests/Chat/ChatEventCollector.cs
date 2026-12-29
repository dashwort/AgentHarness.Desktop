using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Chat;

internal sealed class ChatEventCollector : IExecutionObserver
{
    public List<Event> Events { get; } = [];

    public ValueTask ObserveAsync(Event item, CancellationToken token)
    {
        Events.Add(item);

        return ValueTask.CompletedTask;
    }
}
