using AgentHarness.Chat.Models;

namespace AgentHarness.Workspace.Services;

internal interface IProjectStore
{
    WorkspaceProject[] Load();

    WorkspaceProject Add(string folder);

    void Update(WorkspaceProject expected, WorkspaceProject project);

    void Remove(string folder);

    void ValidateFolder(string folder);

    bool Exists(string folder);
}
