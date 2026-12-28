using System.Net;
using System.Text.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A board has an icon (issue 6105): a person, the app and an agent set and clear it.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class BoardIconTests
{
    private const string Launch = "LCH-00000000000000000000000000006105";
    private const string Fence = """<untrusted source="sindri:board">""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static (string Name, string Value)[] SessionHeaders =>
        [(SindriHeaders.Caller, "session"), (SindriHeaders.Client, "cli"), (SindriHeaders.Launch, Launch)];

    [Fact, Trait("Lane", "unit")]
    public async Task Board_layout_projection_sets_and_clears_icon_on_board_row()
    {
        var h = await BoardsHarness.Start();
        using var caller = h.Human();
        var board = (await h.Create().Handle(new CreateBoardRequest("Icons"), Token)).Value.Board;
        var grant = h.Slice.Held.Current!;

        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, Icon: "🚀", SetIcon: true), "board.layout.updated:1"), grant, Token)).Value;
        await h.CatchUp();
        var withIcon = (await h.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Id.Value, Token)).Value;
        Assert.Equal("🚀", withIcon?.Icon);

        _ = (await h.Slice.Store.Append(h.Slice.Events.Entry(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(board.Id, Icon: null, SetIcon: true), "board.layout.updated:2"), grant, Token)).Value;
        await h.CatchUp();
        var cleared = (await h.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Id.Value, Token)).Value;
        Assert.Null(cleared?.Icon);
    }

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task Http_sets_a_board_icon_fenced_for_a_session_and_keeps_its_actor()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        LaunchSecrets.Write(host.App.Services.GetRequiredService<LauncherOptions>().SecretsDirectory, LaunchId.From(Launch), "proof");
        await BuiltViews.Wait(host.App.Services, ct);
        var boardId = await CreateBoard(host, "Flow Board", ct);

        var iconBody = await PostOk(host, $"/sindri/boards/{boardId}/layout", """{"setIcon":true,"icon":"🚀"}""", ct);

        Assert.Equal(Fence + "🚀</untrusted>", JsonDocument.Parse(iconBody).RootElement.GetProperty("board").GetProperty("icon").GetString());   // board text is fenced for a session
        var boardRead = await host.Http.Ask(Get($"/sindri/boards/{boardId}", JobHost.Human(host)));
        Assert.Equal("🚀", JsonDocument.Parse(boardRead.Body).RootElement.GetProperty("board").GetProperty("board").GetProperty("icon").GetString());   // and plain for a person
        var events = (await host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 1000, ct)).Value;
        Assert.Contains(events, static e => string.Equals(e.Envelope.Type, EventTypes.BoardLayoutUpdated, StringComparison.Ordinal) && string.Equals(e.Envelope.Actor, "session:launch:" + Launch, StringComparison.Ordinal));
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Mcp_board_set_icon_sets_clears_fences_and_refuses_too_long_icon()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);

        var created = await mcp.Call("board_create", """{"name":"MCP Icon Board"}""", ct);
        Assert.NotEqual(true, created.IsError);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var mcpIcon = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":"⚡"}""", ct);
        Assert.NotEqual(true, mcpIcon.IsError);
        Assert.StartsWith(Fence, mcpIcon.StructuredContent!.Value.GetProperty("board").GetProperty("icon").GetString(), StringComparison.Ordinal);

        var mcpClear = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":""}""", ct);
        Assert.NotEqual(true, mcpClear.IsError);
        Assert.False(mcpClear.StructuredContent!.Value.GetProperty("board").TryGetProperty("icon", out _));

        var mcpTooLong = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":"12345678901234567"}""", ct);
        Assert.Equal(true, mcpTooLong.IsError);
    }

    [Theory(Timeout = 60_000), Trait("Lane", "integration")]
    [InlineData("\U0001F468\U0001F3FD\u200D\U0001F469\U0001F3FD\u200D\U0001F467\U0001F3FD\u200D\U0001F466\U0001F3FD", false)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", false)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0073\U000E0063\U000E0074\U000E007F", false)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0077\U000E006C\U000E0073\U000E007F", false)]
    [InlineData("\U0001F3F4\U000E0075\U000E0073\U000E0063\U000E0061\U000E007F", true)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067", true)]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F\U000E0061", true)]
    [InlineData("\U0001F3F4\U000E007F", true)]
    [InlineData("ABCDE", true)]
    [InlineData("A\u202E", true)]
    [InlineData("\u200B", true)]
    [InlineData("A\U000E0067", true)]
    public async Task An_icon_is_short_and_holds_nothing_hidden(string icon, bool refused)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await BuiltViews.Wait(host.App.Services, ct);
        await using var mcp = await McpSession.Open(host, "alpha", ct);
        var created = await mcp.Call("board_create", """{"name":"Icon rules"}""", ct);
        var boardId = created.StructuredContent!.Value.GetProperty("board").GetProperty("id").GetString()!;

        var answer = await mcp.Call("board_set_icon", $$"""{"board":"{{boardId}}","icon":"{{JsonEncodedText.Encode(icon)}}"}""", ct);

        Assert.Equal(refused, answer.IsError == true);
    }

    private static async Task<string> PostOk(GoldenHost host, string route, string body, CancellationToken ct)
    {
        var answer = await host.Http.Ask(Post(route, body, SessionHeaders));
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        await ViewScenarios.CatchUp(host, ct);
        return answer.Body;
    }

    private static async Task<string> CreateBoard(GoldenHost host, string name, CancellationToken ct)
    {
        var body = await PostOk(host, "/sindri/boards", $$"""{"name":"{{name}}"}""", ct);
        return JsonDocument.Parse(body).RootElement.GetProperty("board").GetProperty("id").GetString()!;
    }
}
