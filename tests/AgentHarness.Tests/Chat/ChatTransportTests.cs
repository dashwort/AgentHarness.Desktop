using AgentHarness.Protocol;
using AgentHarness.Adapters.Models;
using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using AgentHarness.Application;
using AgentHarness.Domain;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatTransportTests
{
    [Fact]
    public async Task DoesNotInterpretConversationTextAsAToolCall()
    {
        using var handler = new ChatTransportHandler();

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new("test", Streaming: false), new Uri("http://localhost"), false);

        var request = new Request("run", "read_file ok: ordinary question") with
        {
            Conversation = [new("user", "Question"), new("assistant", Wire.Encode(new Call(BuiltinToolNames.ReadFile)))]
        };

        var state = new State(request, "", "", [], [], new());

        var input = new ContextManager(new JsonModelProtocol()).Build(state, [], 32768).Input;

        await foreach (var _ in model.StreamAsync(input, default))
        {
        }

        Assert.DoesNotContain("tool_calls", handler.Body);
    }

    [Fact]
    public async Task SendsOrdinaryAssistantTurnsToTheProvider()
    {
        using var handler = new ChatTransportHandler();

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new("test", Streaming: false), new Uri("http://localhost"), false);

        var input = new ModelInput([new("system", "system"), new("user", "question"),
            new("assistant", "ordinary answer"), new("user", "follow up")], [], 40);

        await foreach (var _ in model.StreamAsync(input, default))
        {
        }

        Assert.Contains("ordinary answer", handler.Body);
    }

    [Fact]
    public async Task OllamaThinkingIsSeparateFromTheAnswerAndSessionData()
    {
        const string stream = """
            {"message":{"thinking":"first","content":""},"done":false}
            {"message":{"thinking":" step","content":"ok"},"done":true}
            """;

        using var handler = new ChatTransportHandler(stream);

        using var client = new HttpClient(handler);

        var state = new ChatRunState();

        var model = new HttpModel(client, new("qwen3:8b"), new Uri("http://localhost:11434"), true, think: true)
        {
            OnThinking = (part, _) =>
            {
                state.Apply(new("run", "ollama_thinking", part));

                return ValueTask.CompletedTask;
            }
        };

        await foreach (var delta in model.StreamAsync(new([new("user", "question")], [], 100), default))
        {
            state.Apply(new("run", "delta", delta.Text));

            Assert.Null(delta.ReasoningSummary);
        }

        Assert.Equal("ok", state.Text);

        Assert.Equal("first step", state.OllamaThinking);

        Assert.Empty(state.Activities);

        var message = new ChatMessage(ChatRole.Assistant, state.Text)
        {
            OllamaThinking = state.OllamaThinking
        };

        Assert.Contains("first step", ChatProgress.Details(message));

        Assert.DoesNotContain("first step", System.Text.Json.JsonSerializer.Serialize(message));

        state.Apply(new("run", "retry"));

        Assert.Null(state.OllamaThinking);
    }

    [Fact]
    public async Task DisabledOllamaThinkingIgnoresUnexpectedDisplayOutput()
    {
        using var handler = new ChatTransportHandler("""{"message":{"thinking":"ignored","content":"ok"},"done":true}""");

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new("qwen3:8b"), new Uri("http://localhost:11434"), true, think: false)
        {
            OnThinking = (_, _) => throw new InvalidOperationException("Unexpected thinking")
        };

        await foreach (var part in model.StreamAsync(new([new("user", "test")], [], 100), default))
        {
            Assert.DoesNotContain("ignored", part.Text);
        }
    }

    [Fact]
    public async Task ChatCompletionsDoesNotExposeReasoning()
    {
        using var handler = new ChatTransportHandler("""{"choices":[{"message":{"content":"answer","reasoning_summary":"brief","thinking":"private"}}]}""");

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new("test", Streaming: false), new Uri("http://localhost"), false);

        var input = new ModelInput([new("user", "question")], [], 40);

        var deltas = new List<Delta>();

        await foreach (var delta in model.StreamAsync(input, default))
        {
            deltas.Add(delta);
        }

        Assert.DoesNotContain(deltas, delta => delta.ReasoningSummary != null);

        Assert.DoesNotContain(deltas, delta => delta.Text == "private" || delta.ReasoningSummary == "private");
    }

    [Theory]
    [InlineData("gpt-oss:20b", "high", true, "high")]
    [InlineData("qwen3:8b", null, false, "false")]
    [InlineData("qwen3:8b", null, true, "true")]
    [InlineData("unknown", "automatic", false, null)]
    public async Task SendsOllamaEffortInTheExpectedFormat(string name, string? effort, bool enabled, string? expected)
    {
        using var handler = new ChatTransportHandler("""{"message":{"content":"ok"},"done":true}""");

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new(name, Streaming: false), new Uri("http://localhost"), true, null, enabled, effort);

        var input = new ModelInput([new("user", "question")], [], 40);

        await foreach (var _ in model.StreamAsync(input, default))
        {
        }

        using var body = System.Text.Json.JsonDocument.Parse(handler.Body);

        bool present = body.RootElement.TryGetProperty("think", out var value);

        Assert.Equal(expected != null, present);

        if (present)
        {
            Assert.Equal(expected, value.GetRawText().Trim('"'));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequestsReasoningOnlyWhenEnabled(bool think)
    {
        using var handler = new ChatTransportHandler();

        using var http = new HttpClient(handler);

        var model = new HttpModel(http, new("test", Streaming: false), new Uri("http://localhost"), false, think: think);

        var input = new ModelInput([new("user", "question")], [], 40);

        await foreach (var _ in model.StreamAsync(input, default))
        {
        }

        Assert.Equal(think, handler.Body.Contains("reasoning_effort", StringComparison.Ordinal));
    }
}
