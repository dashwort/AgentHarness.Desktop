namespace AgentHarness.Workspace.Services;

internal interface IAttachmentReader
{
    Task<string> ReadAsync(string[] paths, CancellationToken token = default);
}
