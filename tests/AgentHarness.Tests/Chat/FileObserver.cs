using AgentHarness.Core.Domain;
using AgentHarness.Core.Ports.Outbound;

namespace AgentHarness.Tests.Chat;

internal sealed class FileObserver(string path) : IExecutionObserver
{
    public ValueTask ObserveAsync(Event item, CancellationToken token)
    {
        File.AppendAllText(path, item.At.ToString("O") + " " + item.Kind + " " + item.Detail + Environment.NewLine);

        var result = ValueTask.CompletedTask;

        return result;
    }
}
