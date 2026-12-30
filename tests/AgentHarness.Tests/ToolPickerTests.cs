using AgentHarness.Domain;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests;

public sealed class ToolPickerTests
{
    private static readonly Tool[] Tools = [new("read_file", "Open text"), new("list_directory", "List paths")];

    [Theory]
    [InlineData(Profile.ReadOnly, true, false, false)]
    [InlineData(Profile.Project, false, true, false)]
    [InlineData(Profile.Project, true, true, true)]
    [InlineData(Profile.FullAccess, true, true, true)]
    public void ShowsOnlyToolsForCurrentMode(Profile access, bool commands, bool write, bool run)
    {
        Tool[] tools = [Tools[0], new("edit_file", "", Effect: ToolEffect.Write), new("run_command", "", Effect: ToolEffect.Command)];

        var picker = new ToolPickerViewModel(tools, null, _ => { }, access, commands);

        Assert.Single(picker.Filter("read file"));

        Assert.Equal(write, picker.Filter("edit").Any());

        Assert.Equal(run, picker.Filter("run").Any());
    }

    [Fact]
    public void SearchingDoesNotChangeProjectSelections()
    {
        var picker = new ToolPickerViewModel(Tools, ["read_file"], _ => throw new InvalidOperationException());

        Assert.Equal("list_directory", Assert.Single(picker.Filter("PATHS")).Name);

        Assert.True(picker.Selected("read_file"));

        Assert.False(picker.Selected("list_directory"));
    }

    [Fact]
    public void TogglingPreservesHiddenSavedSelectionsAndCannotEnableUnknownTools()
    {
        string[] saved = [];

        var picker = new ToolPickerViewModel(Tools, ["hidden"], names => saved = names);

        picker.Set("read_file", true);

        Assert.Contains("hidden", saved);

        Assert.Contains("read_file", saved);

        Assert.Throws<ArgumentException>(() => picker.Set("other", true));

        picker.Clear();

        Assert.Empty(saved);

        picker.SelectAll();

        Assert.Equal(["read_file", "list_directory"], saved);
    }

    [Fact]
    public void FailedPersistenceDoesNotChangeTheSelection()
    {
        var picker = new ToolPickerViewModel(Tools, null, _ => throw new IOException());

        Assert.Throws<IOException>(() => picker.Set("read_file", false));

        Assert.True(picker.Selected("read_file"));
    }
}
