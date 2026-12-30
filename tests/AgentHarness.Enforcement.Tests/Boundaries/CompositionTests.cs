using Xunit;

namespace AgentHarness.Enforcement.Tests.Boundaries;

public sealed class CompositionTests
{
    [Theory]
    [InlineData("State M(State s) => s with { Outcome = TaskOutcome.Verified };", "AHS003")]
    [InlineData("TaskOutcome M(State s) => CompletionEvaluator.Evaluate(s, Reason.Completed);", "AHS003")]
    [InlineData("TaskOutcome M() => TaskOutcome.Verified;", "AHS003")]
    [InlineData("ChatMessage M(ChatMessage m) => m with { RequiresWorkspaceReview = m.Activities.Length > 0 };", "AHS003")]
    [InlineData("void M(AgentHarness.Composition.RuntimeFactory f) => f.ListToolsAsync(default);", "AHS002")]
    [InlineData("void M(AgentHarness.Ports.Inbound.IAgentRunner r) => r.ResumeAsync(\"id\");", "AHS002")]
    [InlineData("AgentHarness.Adapters.Security.Policy M() => new(null!, null!);", "AHS001")]
    [InlineData("AgentHarness.Application.AgentRunner M() => new(null!, null!, null!, null!, null!);", "AHS001")]
    public void BypassesAreRejected(string member, string diagnostic)
    {
        string source = "using AgentHarness.Domain; using AgentHarness.Chat.Models; class Fixture { " + member + " }";

        var findings = CompositionBoundary.FindConstructions([("fixture", source)]);

        Assert.Contains(findings, finding => finding.StartsWith(diagnostic, StringComparison.Ordinal));
    }

    [Fact]
    public void PresentingAnExistingDecisionIsAllowed()
    {
        const string text = "using AgentHarness.Domain; class Fixture { TaskOutcome? Show(State s) => s.Outcome; }";

        Assert.Empty(CompositionBoundary.FindConstructions([("fixture", text)]));
    }

    [Theory]
    [InlineData("class Broken {")]
    [InlineData("class Missing { MissingType Make() => new(); }")]
    public void UnboundFixturesFailClosed(string fixture)
    {
        Assert.Throws<InvalidDataException>(() => CompositionBoundary.FindConstructions([("fixture", fixture)]));
    }

    [Fact]
    public void DetectorFindsAdapterConstruction()
    {
        var source = "using AgentHarness.Adapters.Security; class Host { Policy Create() => new Policy(null!, null!); }";

        Assert.NotEmpty(CompositionBoundary.FindConstructions([("fixture", source)]));
    }

    [Theory]
    [InlineData("Chat", "Domain")]
    [InlineData("Workspace", "Domain Chat Ports")]
    [InlineData("StudioAdapters", "Domain Chat Workspace Ports Protocol Adapters Composition")]
    [InlineData("Desktop", "Domain Chat Workspace StudioAdapters")]
    public void CompiledStudioProjectsRespectBoundaries(string project, string permitted)
    {
        if (project == "Desktop" && !OperatingSystem.IsWindows())
        {
            return;
        }

        var inputs = new StudioCompilation("AgentHarness." + project);

        var allowed = permitted.Split(' ').Select(name => "AgentHarness." + name);

        var references = inputs.AssemblyReferences().Where(name => name.StartsWith("AgentHarness.", StringComparison.Ordinal));

        Assert.Empty(references.Except(allowed));

        Assert.Empty(CompositionBoundary.Inspect(inputs.Read()));
    }
}
