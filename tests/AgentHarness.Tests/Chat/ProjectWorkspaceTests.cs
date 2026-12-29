using AgentHarness.Adapters.CodeExecution;
using AgentHarness.Adapters.Security;
using AgentHarness.Adapters.SkillCatalog;
using AgentHarness.Adapters.Tools;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Persistence;
using AgentHarness.Core.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ProjectWorkspaceTests
{
    [Fact]
    public void ProjectsRequireExistingFoldersAndRetainSettings()
    {
        var root = Directory.CreateTempSubdirectory();

        string folder = Directory.CreateDirectory(Path.Combine(root.FullName, "project")).FullName;

        var store = new ProjectStore(Path.Combine(root.FullName, "state"));

        var project = store.Add(folder);

        Assert.Equal(Profile.Project, project.Access);

        Assert.Throws<DirectoryNotFoundException>(() => store.Add(Path.Combine(root.FullName, "missing")));

        store.Update(project with
        {
            Access = Profile.Project,
            ReviewFiles = true,
            CommandsEnabled = false,
            EnabledTools = [BuiltinToolNames.ReadFile]
        });

        var loaded = Assert.Single(new ProjectStore(Path.Combine(root.FullName, "state")).Load());

        Assert.Equal(Profile.Project, loaded.Access);

        Assert.True(loaded.ReviewFiles);

        Assert.False(loaded.CommandsEnabled);

        Assert.Equal([BuiltinToolNames.ReadFile], loaded.EnabledTools!);

        Directory.Delete(root.FullName, true);
    }

    [Fact]
    public async Task DisabledToolsCannotBeCalledDirectly()
    {
        var root = Directory.CreateTempSubdirectory();

        var policy = new Policy(root.FullName, new(Profile.Project, CommandsEnabled: false));

        var tools = new Toolbox(root.FullName, new Skills([]), policy,
            enabledTools: [BuiltinToolNames.ReadFile]);

        Assert.DoesNotContain(tools.Tools, t => t.Name == BuiltinToolNames.WriteFile);

        var output = await tools.ExecuteAsync(new(BuiltinToolNames.WriteFile, """{"path":"x.txt","content":"x"}"""), default);

        Assert.True(output.Denied);

        Assert.False(File.Exists(Path.Combine(root.FullName, "x.txt")));

        Directory.Delete(root.FullName, true);
    }
}
