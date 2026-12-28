using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Tests.ContextCalls;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Mcp.McpFenceAssertions;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// board_card_add_many (issue 6102): an agent adds up to 50 cards in one call, each with a title and notes. A refused card refuses the whole call, and the same call
/// with the same key adds nothing twice.
/// </summary>
public sealed class BoardCardAddManyToolTests
{
    private const string Two = """[{"title":"Fix the login","notes":"Start at the token"},{"title":"Write the docs"}]""";

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task One_call_adds_each_card_with_its_title_and_notes()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);

        var added = await Add(mcp, board, "plan-1", Two, ct);

        Assert.NotEqual(true, added.IsError);
        Assert.All(Answers(added), static c => Assert.True(c.GetProperty("added").GetBoolean()));
        var cards = await Cards(mcp, board, ct);
        Assert.Equal(2, cards.Count);
        Assert.Contains("Start at the token", Card(cards, "Fix the login").GetProperty("notes").GetString(), StringComparison.Ordinal);
        Assert.False(Card(cards, "Write the docs").TryGetProperty("notes", out var none) && none.ValueKind == JsonValueKind.String);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_same_call_again_adds_nothing_and_keeps_what_was_written_since()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);
        var first = await Add(mcp, board, "plan-1", Two, ct);
        var id = Answers(first)[0].GetProperty("id").GetString();
        var edited = await mcp.Call("board_card_details", $$"""{"card":"{{id}}","notes":"Changed by a person"}""", ct);

        var again = await Add(mcp, board, "plan-1", Two, ct);

        Assert.All([first, edited, again], static r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(Answers(first).Select(Id), Answers(again).Select(Id), StringComparer.Ordinal);
        Assert.All(Answers(again), static c => Assert.False(c.GetProperty("added").GetBoolean()));
        var cards = await Cards(mcp, board, ct);
        Assert.Equal(2, cards.Count);
        Assert.Contains("Changed by a person", Card(cards, "Fix the login").GetProperty("notes").GetString(), StringComparison.Ordinal);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Another_key_adds_the_cards_again_and_two_equal_titles_are_two_cards()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);
        const string Twins = """[{"title":"Same"},{"title":"Same"}]""";

        var first = await Add(mcp, board, "a", Twins, ct);
        var again = await Add(mcp, board, "a", Twins, ct);
        var other = await Add(mcp, board, "b", Twins, ct);

        Assert.All([first, again, other], static r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(4, (await Cards(mcp, board, ct)).Count);
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("""{"title":"two\nlines"}""")]
    [InlineData("""{"title":"  "}""")]
    [InlineData("""{"notes":"no title"}""")]
    [InlineData("""{"title":"Third","notes":5}""")]
    [InlineData("""{"title":"Third","priority":"high"}""")]
    [InlineData("\"Third\"")]
    public async Task One_refused_card_refuses_the_call_names_it_and_adds_none(string bad)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);

        var sent = await Add(mcp, board, "plan-1", $$"""[{"title":"Good"},{{bad}},{"title":"Also good"}]""", ct);

        Assert.Equal(SindriErrors.InvalidInput.Code, Code(sent));
        Assert.Contains("card 2", Said(sent), StringComparison.Ordinal);
        Assert.Empty(await Cards(mcp, board, ct));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Notes_over_the_limit_refuse_the_call_and_name_the_card()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);

        var sent = await Add(mcp, board, "plan-1", $$"""[{"title":"Good"},{"title":"Long","notes":"{{new string('n', 8001)}}"}]""", ct);

        Assert.Equal(SindriErrors.InvalidInput.Code, Code(sent));
        Assert.Contains("card 2", Said(sent), StringComparison.Ordinal);
        Assert.Empty(await Cards(mcp, board, ct));
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData(0, false)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public async Task A_call_takes_one_to_fifty_cards(int count, bool taken)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);
        var list = string.Join(',', Enumerable.Range(1, count).Select(static n => string.Create(CultureInfo.InvariantCulture, $$"""{"title":"Card {{n}}","notes":"Notes {{n}}"}""")));

        var sent = await Add(mcp, board, "plan-1", $"[{list}]", ct);

        Assert.Equal(taken, sent.IsError != true);
        Assert.Equal(taken ? count : 0, (await Cards(mcp, board, ct)).Count);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_column_the_board_does_not_have_adds_none()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);

        var sent = await mcp.Call("board_card_add_many", $$"""{"board":"{{board}}","key":"plan-1","column":"Nowhere","cards":{{Two}}}""", ct);

        Assert.Equal(SindriErrors.InvalidInput.Code, Code(sent));
        Assert.Empty(await Cards(mcp, board, ct));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_removed_card_stays_removed_when_the_call_is_sent_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = await NewBoard(mcp, ct);
        var id = Answers(await Add(mcp, board, "plan-1", Two, ct))[0].GetProperty("id").GetString();
        var removed = await mcp.Call("board_card_remove", $$"""{"card":"{{id}}"}""", ct);

        var again = await Add(mcp, board, "plan-1", Two, ct);

        Assert.All([removed, again], static r => Assert.NotEqual(true, r.IsError));
        _ = Assert.Single(await Cards(mcp, board, ct));
    }

    private static Task<CallToolResult> Add(McpSession mcp, string board, string key, string cards, CancellationToken ct) =>
        mcp.Call("board_card_add_many", $$"""{"board":"{{board}}","key":"{{key}}","cards":{{cards}}}""", ct);

    private static async Task<string> NewBoard(McpSession mcp, CancellationToken ct) =>
        (await mcp.Call("board_create", """{"name":"Many"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

    private static async Task<List<JsonElement>> Cards(McpSession mcp, string board, CancellationToken ct) =>
        [.. (await mcp.Call("board_get", $$"""{"board":"{{board}}"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("cards").EnumerateArray()];

    private static List<JsonElement> Answers(CallToolResult result) => [.. result.StructuredContent!.Value.GetProperty("cards").EnumerateArray()];

    private static string? Id(JsonElement answer) => answer.GetProperty("id").GetString();

    // why: a title on a board read is fenced, so the card is found by what the fence holds
    private static JsonElement Card(List<JsonElement> cards, string title) =>
        cards.Single(c => c.GetProperty("title").GetString()!.Contains(title, StringComparison.Ordinal));

    private static string Said(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(static b => b.Text));
}
