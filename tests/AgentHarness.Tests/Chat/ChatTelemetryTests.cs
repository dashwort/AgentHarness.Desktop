using AgentHarness.Protocol;
using AgentHarness.Tests.Models;
using AgentHarness.Adapters.Models;
using AgentHarness.Application;
using AgentHarness.Tests.Runtime;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatTelemetryTests
{
    [Fact]
    public async Task ReportsAnEmptyResponseWhenRetriesRunOut()
    {
        var observer = new ChatEventCollector();

        var tools = new RunnerCounter();

        var model = RecordedResponses.From([new(""), new(""), new("")]);

        var runner = new AgentRunner(model, tools, new RunnerStore(),
            new JsonModelProtocol(), new ContextManager(new JsonModelProtocol()), observer);

        var result = await runner.RunAsync(new("empty", "Question"));

        Assert.Equal(AgentHarness.Domain.Reason.ModelError, result.Stop);

        Assert.Contains(observer.Events, item => item.Kind == "model_error" &&
            item.Detail == "The model returned no text or tool call. Retry or choose another model.");
    }

    [Fact]
    public async Task ForwardsOnlyExplicitProviderSummaries()
    {
        var observer = new ChatEventCollector();

        var tools = new RunnerCounter();

        var events = """
            data: {"type":"response.reasoning_summary_text.delta","delta":"Checked the inputs."}

            data: {"type":"response.output_text.delta","delta":"Answer"}

            data: {"type":"response.completed","response":{"status":"completed","output":[],"usage":{"input_tokens":12,"output_tokens":3}}}

            """;

        using var client = new HttpClient(new DiscoveryHandler(events));

        var model = new OpenAiResponsesModel(client, new("recorded"), new Uri("https://api.openai.com/v1"));

        var runner = new AgentRunner(model, tools, new RunnerStore(),
            new JsonModelProtocol(), new ContextManager(new JsonModelProtocol()), observer);

        await runner.RunAsync(new("chat", "Question"));

        Assert.Contains(observer.Events, item => item.Kind == "reasoning_summary" && item.Detail == "Checked the inputs.");
    }

    [Fact]
    public async Task ReportsContextAndUsageWithoutChangingLegacyEvents()
    {
        var observer = new ChatEventCollector();

        var tools = new RunnerCounter();

        var model = RecordedResponses.From([new("Answer", InputTokens: 12, OutputTokens: 3)]);

        var runner = new AgentRunner(model, tools, new RunnerStore(),
            new JsonModelProtocol(), new ContextManager(new JsonModelProtocol()), observer);

        await runner.RunAsync(new("chat", "Question"));

        var context = Assert.Single(observer.Events, item => item.Kind == "context");

        Assert.True(context.Context!.EstimatedTokens > 0);

        Assert.Equal(8192, context.Context.Window);

        var usage = Assert.Single(observer.Events, item => item.Kind == "usage");

        Assert.Equal(12, usage.ReportedInput);

        Assert.Equal(3, usage.ReportedOutput);

        Assert.Contains(observer.Events, item => item.Kind == "finished");
    }
}
