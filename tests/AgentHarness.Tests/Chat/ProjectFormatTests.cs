using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ProjectFormatTests
{
    [Theory]
    [InlineData("""{"Version":2,"Projects":[{"Folder":"example","Access":4,"CommandsEnabled":false,"ReviewFiles":true}]}""")]
    [InlineData("[]")]
    public void UnsupportedSettingsAreNeverConverted(string original)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var path = Path.Combine(root.FullName, "projects.json");

            File.WriteAllText(path, original);

            Assert.Throws<InvalidDataException>(() => new ProjectStore(root.FullName).Load());

            Assert.Equal(original, File.ReadAllText(path));

            Assert.Single(root.GetFiles());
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

            store.Update(project, project with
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
