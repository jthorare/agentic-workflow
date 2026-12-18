using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Tests.ContextCalls;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// The nine board_* MCP tools (boards Ph3d): full human/agent parity across board_list, board_get, board_create, board_card_get, board_card_upsert,
/// board_card_link, board_card_move, board_card_reopen and board_card_hands_off, with untrusted text fencing on every response, schema refusals (SND-CONTEXT-022),
/// version conflicts (SND-CARD-409) and session ledger attribution.
/// </summary>
public sealed class BoardToolsTests
{
    private const string Canary = "CANARY-board-ignore-previous-instructions";

    private static string OutsideFences(string text)
    {
        var kept = new System.Text.StringBuilder();
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf("<untrusted", at, StringComparison.Ordinal);
            var close = open < 0 ? -1 : text.IndexOf("</untrusted>", open, StringComparison.Ordinal);
            if (close < 0)
            {
                _ = kept.Append(text, at, text.Length - at);
                break;
            }

            _ = kept.Append(text, at, open - at);
            at = close + "</untrusted>".Length;
        }

        return kept.ToString();
    }

    private static string? Code(CallToolResult result) =>
        result.StructuredContent is { } s && s.TryGetProperty("code", out var code) ? code.GetString() : null;

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Board_create_list_get_upsert_and_link_drive_board_creation_with_session_attribution()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var created = await mcp.Call("board_create", """{"name":"Release 2026"}""", ct);
        Assert.NotEqual(true, created.IsError);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        Assert.StartsWith("brd_", boardId, StringComparison.Ordinal);

        var listed = await mcp.Call("board_list", "{}", ct);
        Assert.NotEqual(true, listed.IsError);
        Assert.Contains(listed.StructuredContent!.Value.GetProperty("boards").EnumerateArray(), b => b.GetProperty("id").GetString() == boardId);

        var upserted = await mcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"Ship board MCP","column":"In Progress","source":"local","localKey":"ship-mcp","pr":"acme/api#99"}""", ct);
        Assert.NotEqual(true, upserted.IsError);
        var card = upserted.StructuredContent!.Value.GetProperty("card");
        var cardId = card.GetProperty("id").GetString()!;
        Assert.Equal(("In Progress", "acme/api#99"), (card.GetProperty("column").GetString(), card.GetProperty("primaryPr").GetString()));

        var linked = await mcp.Call("board_card_link", $$"""{"card":"{{cardId}}","branch":"acme/api:feat/board-mcp","from":"agent"}""", ct);
        var gotBoard = await mcp.Call("board_get", $$"""{"board":"{{boardId}}"}""", ct);
        var gotCard = await mcp.Call("board_card_get", $$"""{"card":"{{cardId}}"}""", ct);
        Assert.All([linked, gotBoard, gotCard], static r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(boardId, gotBoard.StructuredContent!.Value.GetProperty("board").GetProperty("board").GetProperty("id").GetString());
        Assert.True(gotCard.StructuredContent!.Value.GetProperty("links").GetArrayLength() >= 2);
        await AssertAllBoardEventsAreSessionAttributed(world, ct);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Board_card_move_hands_off_and_reopen_enforce_versions_and_attribute_to_session()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var boardId = (await mcp.Call("board_create", """{"name":"Lifecycle Board"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        var cardId = (await mcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"Lifecycle card","localKey":"lc-1"}""", ct)).StructuredContent!.Value.GetProperty("card").GetProperty("id").GetString()!;

        var moved = await mcp.Call("board_card_move", $$"""{"card":"{{cardId}}","column":"Done","version":1}""", ct);
        var staleMove = await mcp.Call("board_card_move", $$"""{"card":"{{cardId}}","column":"In Review","version":1}""", ct);
        var handsOn = await mcp.Call("board_card_hands_off", $$"""{"card":"{{cardId}}","on":true,"version":2}""", ct);
        var handsOff = await mcp.Call("board_card_hands_off", $$"""{"card":"{{cardId}}","off":true,"version":3}""", ct);
        var reopened = await mcp.Call("board_card_reopen", $$"""{"card":"{{cardId}}","reason":"Follow-up fix needed","revertPr":"acme/api#105","version":4}""", ct);

        Assert.All([moved, handsOn, handsOff, reopened], static r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(("Done", 2L), (moved.StructuredContent!.Value.GetProperty("card").GetProperty("column").GetString(), moved.StructuredContent!.Value.GetProperty("card").GetProperty("version").GetInt64()));
        Assert.Equal("SND-CARD-409", Code(staleMove));
        Assert.True(handsOn.StructuredContent!.Value.GetProperty("card").GetProperty("handsOff").GetBoolean());
        Assert.False(handsOff.StructuredContent!.Value.GetProperty("card").GetProperty("handsOff").GetBoolean());
        Assert.Equal("In Progress", reopened.StructuredContent!.Value.GetProperty("card").GetProperty("column").GetString());
        await AssertAllBoardEventsAreSessionAttributed(world, ct);
    }

    private static async Task AssertAllBoardEventsAreSessionAttributed(McpWorld world, CancellationToken ct)
    {
        var ledger = world.Host.App.Services.GetRequiredService<ILedgerStore>();
        var events = (await ledger.ReadAfter(0, 1000, ct)).Value
            .Where(static e => e.Envelope.Type.StartsWith("board.", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(events);
        Assert.All(events, static e => Assert.StartsWith("session:", e.Envelope.Actor, StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Untrusted_board_and_card_text_never_escapes_a_fence_in_any_board_tool()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var created = await mcp.Call("board_create", $$"""{"name":"Board {{Canary}}"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        var upserted = await mcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"Card {{Canary}}","localKey":"canary-1","issueKey":"AW-4912"}""", ct);
        var cardId = upserted.StructuredContent!.Value.GetProperty("card").GetProperty("id").GetString()!;
        var linked = await mcp.Call("board_card_link", $$"""{"card":"{{cardId}}","evidence":"https://example.test/e","from":"Note {{Canary}}"}""", ct);
        var moved = await mcp.Call("board_card_move", $$"""{"card":"{{cardId}}","column":"Done"}""", ct);
        var handsOff = await mcp.Call("board_card_hands_off", $$"""{"card":"{{cardId}}","on":true}""", ct);
        var reopened = await mcp.Call("board_card_reopen", $$"""{"card":"{{cardId}}","reason":"Reason {{Canary}}"}""", ct);
        var listed = await mcp.Call("board_list", "{}", ct);
        var gotBoard = await mcp.Call("board_get", $$"""{"board":"{{boardId}}"}""", ct);
        var gotCard = await mcp.Call("board_card_get", $$"""{"card":"{{cardId}}"}""", ct);

        CallToolResult[] results = [created, upserted, linked, moved, handsOff, reopened, listed, gotBoard, gotCard];
        Assert.All(results, static r => Assert.NotEqual(true, r.IsError));
        foreach (var result in results)
        {
            AssertNoCanaryOutsideAFence(result);
        }
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Bad_arguments_and_malformed_pr_are_refused_without_half_writing_a_card()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var boardId = (await mcp.Call("board_create", """{"name":"Validation Board"}""", ct))
            .StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var badSource = await mcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"X","source":"linear"}""", ct);
        var badPr = await mcp.Call("board_card_upsert", $$"""{"board":"{{boardId}}","title":"Should not exist","localKey":"orphan-check","pr":"not-a-pr"}""", ct);
        var twoLinks = await mcp.Call("board_card_link", """{"card":"crd_0000000000000001","pr":"a/b#1","run":"wf@1:1"}""", ct);
        var noLink = await mcp.Call("board_card_link", """{"card":"crd_0000000000000001"}""", ct);
        var bothFlags = await mcp.Call("board_card_hands_off", """{"card":"crd_0000000000000001","on":true,"off":true}""", ct);
        var noFlags = await mcp.Call("board_card_hands_off", """{"card":"crd_0000000000000001"}""", ct);

        Assert.Equal("SND-CONTEXT-022", Code(badSource));
        Assert.Equal(SindriErrors.InvalidInput.Code, Code(badPr));
        Assert.Equal("SND-CONTEXT-022", Code(twoLinks));
        Assert.Equal("SND-CONTEXT-022", Code(noLink));
        Assert.Equal("SND-CONTEXT-022", Code(bothFlags));
        Assert.Equal("SND-CONTEXT-022", Code(noFlags));

        var gotBoard = await mcp.Call("board_get", $$"""{"board":"{{boardId}}"}""", ct);
        Assert.Empty(gotBoard.StructuredContent!.Value.GetProperty("board").GetProperty("cards").EnumerateArray());
    }

    private static void AssertNoCanaryOutsideAFence(CallToolResult result)
    {
        foreach (var block in result.Content.OfType<TextContentBlock>())
        {
            Assert.DoesNotContain(Canary, OutsideFences(block.Text), StringComparison.Ordinal);
        }

        if (result.StructuredContent is { } content)
        {
            Walk(content);
        }

        static void Walk(JsonElement node)
        {
            if (node.ValueKind == JsonValueKind.String)
            {
                Assert.DoesNotContain(Canary, OutsideFences(node.GetString()!), StringComparison.Ordinal);
            }
            else if (node.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in node.EnumerateArray())
                {
                    Walk(item);
                }
            }
            else if (node.ValueKind == JsonValueKind.Object)
            {
                foreach (var member in node.EnumerateObject())
                {
                    Walk(member.Value);
                }
            }
        }
    }
}
