using AgentHarness.Domain;
using AgentHarness.Workspace.ViewModels;
using Xunit;

namespace AgentHarness.Tests;

public sealed class ToolPickerTests
{
    private static readonly Tool[] Tools = [new("read_file", "Open text"), new("list_directory", "List paths")];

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
