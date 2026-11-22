using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Messages;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// The messages_* read tools (messages spec §8.4, M1f, W17) on the seeded store: an MCP call is a session, so the reads answer ids, kinds and counts with no
/// text or name, messages_show and messages_search are refused SND-AUTH-002, the text fields that stay are fenced, and a bad argument is SND-CONTEXT-022.
/// </summary>
public sealed class MessagesToolsTests : IAsyncLifetime
{
    private const string Fence = "<untrusted source=\"slack:messages\"";

    private static readonly string[] _text = ["can you ship the fare table today?", "review the fare table PR?", "and the group path too", "lunch Friday", "Sam Lee", "#harbor", "harbor"];

    private GoldenHost? _host;

    private GoldenHost Host => _host ?? throw new InvalidOperationException("the host isn't started");

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        _host = await GoldenHost.Start(temporary: true, ct);
        await MessageSeed.Seed(Host.App.Services, Host.Home, ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("messages_status", "{}")]
    [InlineData("messages_list", """{"list":"needs-reply"}""")]
    [InlineData("messages_list", """{"list":"unread","max":1}""")]
    [InlineData("messages_conversations", "{}")]
    [InlineData("messages_thread", """{"conversation":"C0HARBOR","ts":"1767771000.000100"}""")]
    public async Task A_session_read_answers_without_text_or_names(string tool, string arguments)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(Host, repo: null, ct);

        var result = await mcp.Call(tool, arguments, ct);

        Assert.NotEqual(true, result.IsError);
        var body = result.StructuredContent!.Value.GetRawText() + Text(result);
        Assert.All(_text, t => Assert.DoesNotContain(t, body, StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Messages_list_answers_the_rows_keys_and_fences_the_newest_text()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(Host, repo: null, ct);

        var result = await mcp.Call("messages_list", """{"list":"needs-reply"}""", ct);

        var rows = result.StructuredContent!.Value.GetProperty("rows");
        Assert.Contains(rows.EnumerateArray(), r => r.GetProperty("key").GetString() == MessageSeed.HarborKey);
        Assert.All(rows.EnumerateArray(), r => Assert.StartsWith(Fence, r.GetProperty("newestText").GetString(), StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Messages_thread_fences_the_root_and_reply_text()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(Host, repo: null, ct);

        var result = await mcp.Call("messages_thread", $$"""{"conversation":"{{MessageSeed.Harbor}}","ts":"{{MessageSeed.AdaRoot}}"}""", ct);

        var thread = result.StructuredContent!.Value;
        Assert.StartsWith(Fence, thread.GetProperty("root").GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.All(thread.GetProperty("replies").EnumerateArray(), r => Assert.StartsWith(Fence, r.GetProperty("text").GetString(), StringComparison.Ordinal));
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("messages_show", """{"conversation":"C0HARBOR"}""")]
    [InlineData("messages_show", """{"conversation":"C0HARBOR","thread":"1767771000.000100"}""")]
    [InlineData("messages_search", """{"query":"fare"}""")]
    public async Task Show_and_search_refuse_a_session_with_auth_002(string tool, string arguments)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(Host, repo: null, ct);

        var result = await mcp.Call(tool, arguments, ct);

        Assert.Equal(true, result.IsError);
        Assert.Equal("SND-AUTH-002", result.StructuredContent!.Value.GetProperty("code").GetString());
        Assert.DoesNotContain("fare table", Text(result), StringComparison.Ordinal);
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("messages_status", """{"list":"unread"}""")]
    [InlineData("messages_list", """{"list":"inbox"}""")]
    [InlineData("messages_list", """{"list":"unread","max":0}""")]
    [InlineData("messages_list", "{}")]
    [InlineData("messages_conversations", """{"starred":"yes"}""")]
    [InlineData("messages_thread", """{"conversation":"C0HARBOR","ts":"yesterday"}""")]
    [InlineData("messages_thread", """{"conversation":"C0HARBOR"}""")]
    public async Task A_bad_argument_is_snd_context_022(string tool, string arguments)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var mcp = await McpSession.Open(Host, repo: null, ct);

        var result = await mcp.Call(tool, arguments, ct);

        Assert.Equal(true, result.IsError);
        Assert.Equal("SND-CONTEXT-022", result.StructuredContent!.Value.GetProperty("code").GetString());
    }

    private static string Text(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(b => b.Text));
}
