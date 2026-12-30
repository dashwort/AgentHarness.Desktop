using System.Text.Json.Nodes;
using AgentHarness.Chat.Models;
using AgentHarness.Domain;
using AgentHarness.StudioAdapters.Persistence;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class StudioLegacyRecoveryTests
{
    [Theory]
    [InlineData(0, Profile.ReadOnly)]
    [InlineData(1, Profile.Project)]
    [InlineData(2, Profile.Project)]
    public void MigratesKnownProjectsWithoutHostAccess(int access, Profile expected)
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            string original = $$"""[{"Folder":"example","Access":{{access}},"EnabledTools":null}]""";

            File.WriteAllText(path, original);

            var project = Assert.Single(new ProjectStore(root.FullName).Load());

            Assert.Equal(expected, project.Access);

            Assert.False(project.CommandsEnabled);

            Assert.True(project.ReviewFiles);

            Assert.Contains(root.GetFiles(), file => file.FullName != path && File.ReadAllText(file.FullName) == original);

            Assert.Contains("\"Version\":3", File.ReadAllText(path));

            Assert.Equal(project, Assert.Single(new ProjectStore(root.FullName).Load()));
        }

        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void RejectsNumericAccessInVersionThree()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            const string original = """{"Version":3,"Projects":[{"Folder":"example","Access":2,"CommandsEnabled":true,"ReviewFiles":false}]}""";

            File.WriteAllText(path, original);

            Assert.Throws<InvalidDataException>(() => new ProjectStore(root.FullName).Load());

            Assert.Equal(original, File.ReadAllText(path));
        }

        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task MigratesLegacyChatWithoutGrantingHostAccess()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(root.FullName);

            var saved = await store.SaveAsync(ChatConversation.Create("Legacy", "workspace", "model"));

            string path = Path.Combine(root.FullName, saved.Id + ".json");

            var node = JsonNode.Parse(await File.ReadAllTextAsync(path))!;

            node["options"]!["access"] = 1;

            string original = node.ToJsonString();

            await File.WriteAllTextAsync(path, original);

            var chat = await store.LoadAsync(saved.Id);

            Assert.Equal(Profile.Project, chat.Options.Access);

            Assert.False(chat.Options.CommandsEnabled);

            Assert.True(chat.Options.ReviewFiles);

            Assert.Contains(root.GetFiles(), file => file.FullName != path && File.ReadAllText(file.FullName) == original);
        }

        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task UnknownChatAccessIsPreserved()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(root.FullName);

            var saved = await store.SaveAsync(ChatConversation.Create("Legacy", "workspace", "model"));

            string path = Path.Combine(root.FullName, saved.Id + ".json");

            var node = JsonNode.Parse(await File.ReadAllTextAsync(path))!;

            node["options"]!["access"] = 99;

            string original = node.ToJsonString();

            await File.WriteAllTextAsync(path, original);

            Assert.Empty(await store.ListAsync());

            Assert.Equal(original, await File.ReadAllTextAsync(path));

            Assert.Single(store.Warnings);
        }

        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public async Task AmbiguousLegacyChatIsPreserved()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            var store = new ChatStore(root.FullName);

            var saved = await store.SaveAsync(ChatConversation.Create("Legacy", "workspace", "model"));

            string path = Path.Combine(root.FullName, saved.Id + ".json");

            string original = (await File.ReadAllTextAsync(path)).Replace(
                "\"access\":\"ReadOnly\"", "\"access\":1,\"Access\":\"FullAccess\"");

            await File.WriteAllTextAsync(path, original);

            Assert.Empty(await store.ListAsync());

            Assert.Equal(original, await File.ReadAllTextAsync(path));

            Assert.Single(store.Warnings);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [Fact]
    public void TranslatesLegacyToolSelection()
    {
        var root = Directory.CreateTempSubdirectory();

        try
        {
            string path = Path.Combine(root.FullName, "projects.json");

            File.WriteAllText(path, """[{"Folder":"example","Access":1,"EnabledTools":["apply_patch","read_file","edit_file"]}]""");

            var project = Assert.Single(new ProjectStore(root.FullName).Load());

            Assert.Equal(["edit_file", "read_file"], project.EnabledTools!);
        }
        finally
        {
            root.Delete(true);
        }
    }

}
