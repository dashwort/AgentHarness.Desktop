using Xunit;

namespace AgentHarness.Enforcement.Tests.Boundaries;

public sealed class PresentationBoundaryTests
{
    [Fact]
    public void ViewsAndModelsDoNotParseProtocolOrPersistenceData()
    {
        var root = Path.Combine(SolutionRoot.FindRoot(), "src");

        foreach (var project in new[] { "AgentHarness.Chat", "AgentHarness.Workspace", "AgentHarness.Desktop" })
        {
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
                {
                    continue;
                }

                var text = File.ReadAllText(file);

                Assert.DoesNotContain("AgentHarness.Protocol", text);

                Assert.DoesNotContain("System.Text.Json", text);
            }
        }
    }

    [Fact]
    public void ViewsConsumePresentationStateWithoutReadingRuntimeOrStores()
    {
        var folder = Path.Combine(SolutionRoot.FindRoot(), "src", "AgentHarness.Desktop", "Views");

        foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);

            Assert.DoesNotMatch(@"\.(Runs|Library|Providers|FindProject)\b", source);

            Assert.DoesNotContain("Workspace.Controllers", source);
        }
    }

    [Fact]
    public void ViewModelsAreIndependentOfWinUiAndViews()
    {
        var root = SolutionRoot.FindRoot();

        var folder = Path.Combine(root, "src", "AgentHarness.Workspace", "ViewModels");

        Assert.True(Directory.Exists(folder));

        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);

        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var text = File.ReadAllText(file);

            Assert.DoesNotMatch(@"\basync\s+void\b", text);

            Assert.DoesNotContain("Microsoft.UI", text);

            Assert.DoesNotContain("MainWindow", text);

            Assert.DoesNotContain("AgentHarness.Desktop.Views", text);

            Assert.DoesNotContain("AgentHarness.Desktop.Controls", text);

            Assert.DoesNotContain("AgentHarness.Adapters", text);
        }
    }

    [Theory]
    [InlineData("AgentHarness.Desktop")]
    [InlineData("AgentHarness.Workspace")]
    [InlineData("AgentHarness.Chat")]
    public void RuntimeAdaptersStayOutsidePresentation(string project)
    {
        var root = Path.Combine(SolutionRoot.FindRoot(), "src", project);

        Assert.DoesNotContain("AgentHarness.Adapters", File.ReadAllText(Path.Combine(root, project + ".csproj")));

        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            {
                continue;
            }

            Assert.DoesNotContain("AgentHarness.Adapters", File.ReadAllText(file));
        }
    }

    [Theory]
    [InlineData("AgentHarness.Chat")]
    [InlineData("AgentHarness.Workspace")]
    public void ModelsAndViewModelsUsePortsForExternalOperations(string project)
    {
        var root = Path.Combine(SolutionRoot.FindRoot(), "src", project);

        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            {
                continue;
            }

            var source = File.ReadAllText(file);

            Assert.DoesNotContain("AgentHarness.Composition", source);

            Assert.DoesNotContain("AgentHarness.StudioAdapters", source);

            Assert.DoesNotContain("ChatAgentHost", source);

            Assert.DoesNotMatch(@"\b(File|Directory)\.", source);
        }
    }

    [Fact]
    public void OnlyXamlBackingTypesUsePartial()
    {
        var root = Path.Combine(SolutionRoot.FindRoot(), "src");

        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            {
                continue;
            }

            if (File.ReadAllText(file).Contains("partial class "))
            {
                Assert.True(File.Exists(Path.ChangeExtension(file, ".xaml")), file);
            }
        }
    }
}
