using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Chat.Hosting;

/// <summary>Preserves the session trace while forwarding events to the chat view.</summary>
internal sealed class ChatObserver(IExecutionObserver trace, IExecutionObserver view) : IExecutionObserver
{
    public async ValueTask ObserveAsync(Event item, CancellationToken token)
    {
        await trace.ObserveAsync(item, token);

        await view.ObserveAsync(item, token);
    }
}
