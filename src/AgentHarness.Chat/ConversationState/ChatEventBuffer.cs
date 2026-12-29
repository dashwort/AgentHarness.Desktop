using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;
using AgentHarness.Core.Domain;

namespace AgentHarness.Chat.ConversationState;

/// <summary>Buffers ordered runtime events with bounded backpressure.</summary>
public sealed class ChatEventBuffer
{
    private readonly Channel<Event> _channel;

    /// <summary>Creates a buffer with the given maximum number of events.</summary>
    public ChatEventBuffer(int capacity = 2048)
    {
        _channel = Channel.CreateBounded<Event>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
    }

    /// <summary>Publishes an event, waiting for space when necessary.</summary>
    public ValueTask PublishAsync(Event item, CancellationToken token = default)
    {
        var pending = _channel.Writer.WriteAsync(item, token);

        return pending;
    }

    /// <summary>Reads the next event if one is available.</summary>
    public bool TryRead([NotNullWhen(true)] out Event? item)
    {
        bool available = _channel.Reader.TryRead(out item);

        return available;
    }
}
