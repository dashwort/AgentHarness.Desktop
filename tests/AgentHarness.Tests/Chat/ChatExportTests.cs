using AgentHarness.Chat.Models;
using AgentHarness.Chat.Presentation;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatExportTests
{
    [Theory]
    [InlineData("""{"api_key":"my-secret-value","other":"safe"}""")]
    [InlineData("""{"password": "my-secret-value with spaces"}""")]
    [InlineData("""{'token': 'my-secret-value'}""")]
    public void RedactsQuotedCredentialValues(string text)
    {
        var chat = ChatConversation.Create("Review", "workspace", "recorded") with
        {
            Messages = [new(ChatRole.User, text)]
        };

        string export = ChatExport.Render(chat);

        Assert.DoesNotContain("my-secret-value", export);

        Assert.Contains("[redacted]", export);
    }

    [Fact]
    public void RedactsCommonCredentialsAndOmitsAttachmentSnapshots()
    {
        var chat = ChatConversation.Create("Review", "workspace", "recorded") with
        {
            Messages =
            [
                new(ChatRole.User, "Use token=secretvalue")
                {
                    AttachmentContent = "private file contents"
                },
                new(ChatRole.Assistant, "Bearer abcdef123456")
            ]
        };

        string export = ChatExport.Render(chat);

        Assert.Contains("# Review", export);

        Assert.Contains("[redacted]", export);

        Assert.DoesNotContain("secretvalue", export);

        Assert.DoesNotContain("abcdef123456", export);

        Assert.DoesNotContain("private file contents", export);
    }
}
