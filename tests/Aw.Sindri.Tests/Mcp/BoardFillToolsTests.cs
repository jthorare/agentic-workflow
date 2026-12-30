using Aw.Sindri.Core;
using Aw.Sindri.Features.LinearConnection;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ContextCalls;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using static Aw.Sindri.Tests.Mcp.McpFenceAssertions;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// What an agent needs to fill in a card (issue 6102): board_card_details sets notes, priority, due date and labels, board_card_upsert brings an issue in by its key, and repo_list
/// and linear_team_list name what a board or a card can point at.
/// </summary>
public sealed class BoardFillToolsTests
{
    private const string Canary = "CANARY-fill-ignore-previous-instructions";

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Board_card_details_sets_each_field_and_leaves_the_ones_left_out()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var (_, id) = await NewCard(mcp, ct);

        var set = await mcp.Call("board_card_details", $$"""{"card":"{{id}}","title":"Renamed {{Canary}}","notes":"Goal: {{Canary}}","priority":"high {{Canary}}","due":"2027-01-05 {{Canary}}","labels":"mcp {{Canary}}"}""", ct);
        var edited = await mcp.Call("board_card_details", $$"""{"card":"{{id}}","priority":"low","labels":""}""", ct);

        Assert.All([set, edited], static r => Assert.NotEqual(true, r.IsError));
        AssertNoCanaryOutsideAFence(set, Canary);
        AssertNoCanaryOutsideAFence(edited, Canary);
        var written = edited.StructuredContent!.Value.GetProperty("card");
        Assert.Contains("Renamed", written.GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Contains(Canary, written.GetProperty("notes").GetString(), StringComparison.Ordinal);
        Assert.Contains("low", written.GetProperty("priority").GetString(), StringComparison.Ordinal);
        Assert.Contains("2027-01-05", written.GetProperty("due").GetString(), StringComparison.Ordinal);
        Assert.False(written.TryGetProperty("labels", out _));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task The_fields_of_a_removed_card_stay_fenced_on_its_board()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var (onBoard, id) = await NewCard(mcp, ct);
        var set = await mcp.Call("board_card_details", $$"""{"card":"{{id}}","notes":"{{Canary}}","priority":"{{Canary}}","due":"{{Canary}}","labels":"{{Canary}}"}""", ct);
        var removed = await mcp.Call("board_card_remove", $$"""{"card":"{{id}}"}""", ct);
        Assert.All([set, removed], static r => Assert.NotEqual(true, r.IsError));

        var board = await mcp.Call("board_get", $$"""{"board":"{{onBoard}}"}""", ct);

        Assert.NotEqual(true, board.IsError);
        Assert.Contains(Canary, board.StructuredContent!.Value.GetProperty("board").GetProperty("removed")[0].GetProperty("notes").GetString(), StringComparison.Ordinal);
        AssertNoCanaryOutsideAFence(board, Canary);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task A_title_that_is_only_an_issue_key_makes_the_card_of_that_issue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = (await mcp.Call("board_create", """{"name":"Keys"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var first = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-12"}""", ct);
        var again = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-12"}""", ct);
        var plain = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-13","source":"local"}""", ct);

        Assert.All([first, again, plain], static r => Assert.NotEqual(true, r.IsError));
        Assert.Contains("AW-12", Card(first).GetProperty("issueKey").GetString(), StringComparison.Ordinal);
        Assert.Equal(Card(first).GetProperty("id").GetString(), Card(again).GetProperty("id").GetString());
        Assert.False(Card(plain).TryGetProperty("issueKey", out var key) && key.GetString() is not null);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task An_upsert_by_key_leaves_a_removed_card_removed_and_says_so()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = (await mcp.Call("board_create", """{"name":"Removed"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        var id = Card(await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-12"}""", ct)).GetProperty("id").GetString();
        var removed = await mcp.Call("board_card_remove", $$"""{"card":"{{id}}"}""", ct);
        Assert.NotEqual(true, removed.IsError);

        var again = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-12"}""", ct);

        Assert.NotEqual(true, again.IsError);
        Assert.True(Card(again).GetProperty("removed").GetBoolean());
        Assert.False(again.StructuredContent!.Value.GetProperty("changed").GetBoolean());
        Assert.Contains("removed from its board", string.Concat(again.Content.OfType<TextContentBlock>().Select(static b => b.Text)), StringComparison.Ordinal);
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("\"pr\":\"acme/api#7\"")]
    [InlineData("\"localKey\":\"k-1\"")]
    [InlineData("\"issueKey\":\"AW-12\"")]
    public async Task A_key_title_beside_a_pr_or_a_key_of_its_own_is_refused_and_writes_no_card(string extra)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);
        var board = (await mcp.Call("board_create", """{"name":"Both"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var sent = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"AW-12",{{extra}}}""", ct);
        var read = await mcp.Call("board_get", $$"""{"board":"{{board}}"}""", ct);

        Assert.Equal(SindriErrors.InvalidInput.Code, Code(sent));
        Assert.Equal(0, read.StructuredContent!.Value.GetProperty("board").GetProperty("cards").GetArrayLength());
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Linear_team_list_names_each_team_and_fences_its_name()
    {
        var ct = TestContext.Current.CancellationToken;
        var unset = new LinearKeyStateView("notSet", CheckedAt: null);
        var facts = new FakeLinearConnectionFacts().Answering(new LinearConnectionView(unset, unset, [new LinearConnectionTeamView("team-1", "ENG", Canary)]));
        await using var world = await McpWorld.Start(ct, extra: services => services.AddSingleton<ILinearConnectionFacts>(facts));
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var teams = await mcp.Call("linear_team_list", "{}", ct);

        Assert.NotEqual(true, teams.IsError);
        var team = teams.StructuredContent!.Value.GetProperty("teams")[0];
        Assert.Equal("ENG", team.GetProperty("key").GetString());
        Assert.Contains(Canary, team.GetProperty("name").GetString(), StringComparison.Ordinal);
        AssertNoCanaryOutsideAFence(teams, Canary);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Repo_list_and_linear_team_list_name_the_profiles_repos_and_teams()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var world = await McpWorld.Start(ct);
        await using var mcp = await McpSession.Open(world.Host, "alpha", ct);

        var repos = await mcp.Call("repo_list", "{}", ct);
        var teams = await mcp.Call("linear_team_list", "{}", ct);

        Assert.All([repos, teams], static r => Assert.NotEqual(true, r.IsError));
        Assert.Equal(["alpha", "beta", "gamma"], repos.StructuredContent!.Value.GetProperty("repos").EnumerateArray().Select(static r => r.GetProperty("name").GetString()), StringComparer.Ordinal);
        Assert.Equal(0, teams.StructuredContent!.Value.GetProperty("teams").GetArrayLength());
    }

    private static System.Text.Json.JsonElement Card(CallToolResult result) => result.StructuredContent!.Value.GetProperty("card");

    private static async Task<(string Board, string Id)> NewCard(McpSession mcp, CancellationToken ct)
    {
        var board = (await mcp.Call("board_create", """{"name":"Fill"}""", ct)).StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;
        var upserted = await mcp.Call("board_card_upsert", $$"""{"board":"{{board}}","title":"Fill me","localKey":"fill-1"}""", ct);
        return (board, Card(upserted).GetProperty("id").GetString()!);
    }
}
