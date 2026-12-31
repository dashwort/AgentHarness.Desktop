using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.ViewModels;

internal sealed class ProviderProbe
{
    private CancellationTokenSource? _source;
    private string? _id;
    private Task? _pending;

    internal bool Active => _source != null;

    internal void Cancel()
    {
        _source?.Cancel();
    }

    internal Task? Pending(string id)
    {
        bool same = _id == id && _source?.IsCancellationRequested == false;

        var pending = same ? _pending : null;

        return pending;
    }

    internal Task StartAsync(ChatConversation chat, Func<ChatConversation, CancellationToken, Task> discover,
        Action<ChatConversation, Exception> failed)
    {
        Cancel();

        _id = chat.Id;

        _pending = RunAsync(chat, discover, failed);

        return _pending;
    }

    private async Task RunAsync(ChatConversation chat, Func<ChatConversation, CancellationToken, Task> discover,
        Action<ChatConversation, Exception> failed)
    {
        using var source = new CancellationTokenSource();

        _source = source;

        try
        {
            await discover(chat, source.Token);
        }
        catch (Exception error)
        {
            if (!source.IsCancellationRequested)
            {
                failed(chat, error);
            }
        }
        finally
        {
            if (_source == source)
            {
                _source = null;
            }
        }
    }
}
