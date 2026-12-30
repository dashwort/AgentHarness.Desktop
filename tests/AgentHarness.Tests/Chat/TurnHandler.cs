using AgentHarness.Domain;
using System.Net;
using System.Text.Json;

namespace AgentHarness.Tests.Chat;

internal sealed class TurnHandler(bool write, bool direct = false) : HttpMessageHandler
{
    private int _step;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        object message = new
        {
            role = "assistant",
            content = "Answer"
        };

        int step = _step++;

        if (direct)
        {
            step = -1;
        }

        if (step == 0)
        {
            message = Tool(BuiltinToolNames.CreatePlan, new
            {
                steps = new[] { write ? "write_file approved.txt" : "list_directory ." }
            });
        }
        else if (write && step == 1)
        {
            message = Tool(BuiltinToolNames.WriteFile, new
            {
                path = "approved.txt",
                content = "OK"
            });
        }
        else if (step == 1)
        {
            message = Tool(BuiltinToolNames.ListDirectory, new
            {
                path = "."
            });
        }

        var result = Reply(message);

        return result;
    }

    private static object Tool(string name, object arguments)
    {
        var message = new
        {
            role = "assistant",
            content = "",
            tool_calls = new[] { new { function = new { name, arguments } } }
        };

        return message;
    }

    private static Task<HttpResponseMessage> Reply(object message)
    {
        var json = JsonSerializer.Serialize(new
        {
            message,
            done = true,
            eval_count = 1,
            prompt_eval_count = 5
        });

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json)
        };

        var result = Task.FromResult(response);

        return result;
    }
}
