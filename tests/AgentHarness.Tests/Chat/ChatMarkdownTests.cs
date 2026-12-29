using AgentHarness.Chat.Presentation;
using Xunit;

namespace AgentHarness.Tests.Chat;

public class ChatMarkdownTests
{
    [Fact]
    public void PreservesCodeAndClassifiesCommonTokens()
    {
        const string code = "var value = \"hello\"; // note\nreturn 42;";

        var tokens = ChatMarkdown.CodeTokens(code, "csharp");

        Assert.Equal(code, string.Concat(tokens.Select(token => token.Text)));

        Assert.Contains(tokens, token => token.Kind == "keyword" && token.Text == "var");

        Assert.Contains(tokens, token => token.Kind == "string" && token.Text == "\"hello\"");

        Assert.Contains(tokens, token => token.Kind == "comment" && token.Text == "// note");

        Assert.Contains(tokens, token => token.Kind == "number" && token.Text == "42");
    }

    [Fact]
    public void UnknownCodeRemainsPlainText()
    {
        var tokens = ChatMarkdown.CodeTokens("<script>42</script>", "unknown");

        Assert.All(tokens, token => Assert.Equal("plain", token.Kind));

        Assert.Equal("<script>42</script>", string.Concat(tokens.Select(token => token.Text)));
    }

    [Fact]
    public void RecognizesTablesAndEscapedPipes()
    {
        Assert.True(ChatMarkdown.IsTableSeparator("| :--- | ---: |"));

        Assert.False(ChatMarkdown.IsTableSeparator("| -- | text |"));

        Assert.Equal(new[] { "a|b", "`c|d`" }, ChatMarkdown.TableRow(@"| a\|b | `c|d` |"));
    }

    [Fact]
    public void HandlesLongCodeDelimitersAndEscapedBackslashes()
    {
        Assert.Equal(new[] { "``a|b``", "c" }, ChatMarkdown.TableRow("| ``a|b`` | c |"));

        Assert.Equal(new[] { @"a\", "b" }, ChatMarkdown.TableRow(@"| a\\| b |"));
    }

    [Fact]
    public void RecognizesLanguageSpecificComments()
    {
        var python = ChatMarkdown.CodeTokens("x = 10 // 2 # floor", "python");

        Assert.Contains(python, token => token.Kind == "number" && token.Text == "2");

        Assert.Contains(python, token => token.Kind == "comment" && token.Text == "# floor");

        var javascript = ChatMarkdown.CodeTokens("const url = `https://example.test`; // done", "js");

        Assert.Contains(javascript, token => token.Kind == "string" && token.Text == "`https://example.test`");

        Assert.Contains(javascript, token => token.Kind == "comment" && token.Text == "// done");
    }
}
