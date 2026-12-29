using AgentHarness.Adapters.Security;
using System.Text.Json;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ProjectMigrationTests
{
    [Fact]
    public void VersionTwoSettingsKeepRestrictionsAndBackup()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            const string original = """{"Version":2,"Projects":[{"Folder":"example","Access":4,"CommandsEnabled":false,"ReviewFiles":true,"EnabledTools":["apply_patch"]}]}""";

            File.WriteAllText(path, original);

            var store = new ProjectStore(root.FullName);

            var project = Assert.Single(store.Load());

            Assert.Equal(Profile.Project, project.Access);

            Assert.False(project.CommandsEnabled);

            Assert.True(project.ReviewFiles);

            Assert.Equal(["edit_file"], project.EnabledTools);

            store.Update(project);

            Assert.Equal(original, File.ReadAllText(path + ".legacy.bak"));

            Assert.Contains("\"Version\":3", File.ReadAllText(path));

            Assert.Equal(project.Access, Assert.Single(store.Load()).Access);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData(0, Profile.Project)]
    [InlineData(1, Profile.Project)]
    [InlineData(2, Profile.FullAccess)]
    [InlineData(3, Profile.ReadOnly)]
    public void LegacyValuesAndSelectionsArePreserved(int value, Profile expected)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root.FullName, "project")).FullName;

            string state = Directory.CreateDirectory(Path.Combine(root.FullName, "state")).FullName;

            string path = Path.Combine(state, "projects.json");

            string original = JsonSerializer.Serialize(new[] { new { Folder = folder, Access = value, EnabledTools = new[] { "apply_patch" } } });

            File.WriteAllText(path, original);

            var store = new ProjectStore(state);

            var project = Assert.Single(store.Load());

            Assert.Equal(expected, project.Access);

            Assert.Equal(value == 0, project.ReviewFiles);

            Assert.Equal(value == 2, project.CommandsEnabled);

            Assert.Equal(["edit_file"], project.EnabledTools);

            store.Update(project);

            Assert.Contains("\"Version\":3", File.ReadAllText(path));

            Assert.Equal(original, File.ReadAllText(path + ".legacy.bak"));

            Assert.Equal(project.Access, Assert.Single(new ProjectStore(state).Load()).Access);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void NewProjectsDefaultToProjectAndReopeningPreservesReadOnlyAndEmptySelection()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root.FullName, "project")).FullName;

            var store = new ProjectStore(Path.Combine(root.FullName, "state"));

            var project = store.Add(folder);

            Assert.Equal(Profile.Project, project.Access);

            store.Update(project with
            {
                Access = Profile.ReadOnly,
                EnabledTools = []
            });

            var reopened = new ProjectStore(Path.Combine(root.FullName, "state")).Add(folder);

            Assert.Equal(Profile.ReadOnly, reopened.Access);

            Assert.Empty(reopened.EnabledTools!);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void UnknownLegacyAccessLeavesOriginalRecoverable()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            const string original = """[{"Folder":"example","Access":99}]""";

            File.WriteAllText(path, original);

            Assert.Throws<InvalidDataException>(() => new ProjectStore(root.FullName).Load());

            Assert.Equal(original, File.ReadAllText(path));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData(true, Profile.Project)]
    [InlineData(false, Profile.ReadOnly)]
    public void LegacyConversationRegistrationNeverEnablesCommands(bool review, Profile access)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string folder = Directory.CreateDirectory(Path.Combine(root.FullName, "project")).FullName;

            var store = new ProjectStore(Path.Combine(root.FullName, "state"));

            var project = store.AddLegacy(folder, review);

            Assert.Equal(access, project.Access);

            Assert.False(project.CommandsEnabled);

            Assert.Equal(review, project.ReviewFiles);

            Assert.Equal(project, Assert.Single(store.Load()));
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData("""{"Version":2,"Projects":[{"Folder":"x"}]}""")]
    [InlineData("""{"Version":2,"Projects":[{"Folder":"x","Access":4}]}""")]
    public void IncompleteVersionedSettingsCannotGrantAccess(string json)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            File.WriteAllText(path, json);

            Assert.Throws<InvalidDataException>(() => new ProjectStore(root.FullName).Load());

            Assert.Equal(json, File.ReadAllText(path));
        }
        finally
        {
            root.Delete(true);
        }
    }
}
