using System.Net;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.ContextCalls;
using Aw.Sindri.Tests.Jobs;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Board archive / delete coverage: archiving hides a board from active reads, keeps default 'repo:*' boards from being recreated,
/// frees the board name for reuse, supports restore (archived: false), and works through POST /sindri/boards/{board}/archive,
/// DELETE /sindri/boards/{board}, and the MCP board_archive tool.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class ArchiveBoardTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Archiving_a_default_repo_board_hides_it_and_never_recreates_it_on_later_reads()
    {
        var h = await BoardsHarness.Start();
        using var caller = h.Human();
        _ = (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value;
        await h.CatchUp();

        var service = Archiver(h);
        var archived = await service.Handle(new ArchiveBoardRequest(BoardsHarness.AwBoard, Archived: true), Token);
        Assert.True(archived.IsSuccess);
        Assert.True(archived.Value.Board.Archived);
        Assert.True(archived.Value.Sequence > 0);
        await h.CatchUp();

        // Subsequent reads must omit the archived default board and must NOT append another board.created for it.
        var afterFirst = (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value.Boards;
        var afterSecond = (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value.Boards;
        Assert.Equal([BoardsHarness.WebBoard], afterFirst.Select(static b => b.Id.Value), StringComparer.Ordinal);
        Assert.Equal([BoardsHarness.WebBoard], afterSecond.Select(static b => b.Id.Value), StringComparer.Ordinal);
        Assert.Equal(2, h.Created().Count);

        // Direct read by archived id answers SND-BOARD-404.
        var direct = await h.Reads().Handle(new GetBoardsRequest(BoardsHarness.AwBoard), Token);
        Assert.Equal(SindriErrors.BoardNotFound.Code, direct.Error.Code);

        // Archiving again is idempotent (Sequence == 0).
        var repeat = await service.Handle(new ArchiveBoardRequest(BoardsHarness.AwBoard, Archived: true), Token);
        Assert.True(repeat.IsSuccess);
        Assert.Equal(0, repeat.Value.Sequence);

        // Restoring makes it visible again.
        var restored = await service.Handle(new ArchiveBoardRequest(BoardsHarness.AwBoard, Archived: false), Token);
        Assert.True(restored.IsSuccess);
        Assert.False(restored.Value.Board.Archived);
        await h.CatchUp();
        var visible = (await h.Reads().Handle(new GetBoardsRequest(), Token)).Value.Boards;
        Assert.Contains(visible, b => string.Equals(b.Id.Value, BoardsHarness.AwBoard, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Archiving_a_custom_board_frees_its_name_for_a_new_board()
    {
        var h = await BoardsHarness.Start();
        using var caller = h.Human();
        var first = (await h.Create().Handle(new CreateBoardRequest("Roadmap", "Agentic-Workflow"), Token)).Value;
        await h.CatchUp();

        var duplicate = await h.Create().Handle(new CreateBoardRequest("Roadmap", "Agentic-Workflow"), Token);
        Assert.Equal(SindriErrors.BoardNameTaken.Code, duplicate.Error.Code);

        var archived = await Archiver(h).Handle(new ArchiveBoardRequest(first.Board.Id.Value, Archived: true), Token);
        Assert.True(archived.IsSuccess);
        await h.CatchUp();

        var fresh = await h.Create().Handle(new CreateBoardRequest("Roadmap", "Agentic-Workflow"), Token);
        Assert.True(fresh.IsSuccess);
        Assert.NotEqual(first.Board.Id, fresh.Value.Board.Id);
    }

    [Fact(Timeout = 60_000), Trait("Lane", "integration")]
    public async Task Http_delete_and_archive_routes_and_mcp_board_archive_work_end_to_end()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await JobHost.Start(ct);
        await ViewScenarios.CatchUp(host, ct);
        var human = JobHost.Human(host);

        var firstId = await CreateBoard(host, human, "Board One", ct);
        var secondId = await CreateBoard(host, human, "Board Two", ct);

        // DELETE /sindri/boards/{board} archives Board One.
        var deleted = await host.Http.Ask(Delete($"/sindri/boards/{firstId}", human));
        Assert.Equal(HttpStatusCode.OK, deleted.Status);
        using (var doc = JsonDocument.Parse(deleted.Body))
        {
            Assert.True(doc.RootElement.GetProperty("board").GetProperty("archived").GetBoolean());
        }

        await ViewScenarios.CatchUp(host, ct);
        var afterDelete = await host.Http.Ask(Get("/sindri/boards", human));
        Assert.Equal(HttpStatusCode.OK, afterDelete.Status);
        Assert.DoesNotContain(firstId, afterDelete.Body, StringComparison.Ordinal);
        Assert.Contains(secondId, afterDelete.Body, StringComparison.Ordinal);

        // POST /sindri/boards/{board}/archive with archived: false restores Board One.
        var restored = await host.Http.Ask(Post($"/sindri/boards/{firstId}/archive", """{"archived":false}""", human));
        Assert.Equal(HttpStatusCode.OK, restored.Status);
        await ViewScenarios.CatchUp(host, ct);
        var afterRestore = await host.Http.Ask(Get("/sindri/boards", human));
        Assert.Contains(firstId, afterRestore.Body, StringComparison.Ordinal);

        // MCP board_archive archives Board Two and fences board name.
        await using var mcp = await McpSession.Open(host, "alpha", ct);
        var mcpArchived = await mcp.Call("board_archive", $$"""{"board":"{{secondId}}"}""", ct);
        Assert.NotEqual(true, mcpArchived.IsError);
        var listAfterMcp = await host.Http.Ask(Get("/sindri/boards", human));
        Assert.DoesNotContain(secondId, listAfterMcp.Body, StringComparison.Ordinal);
        Assert.Contains(firstId, listAfterMcp.Body, StringComparison.Ordinal);
    }

    private static ArchiveBoardService Archiver(BoardsHarness h) =>
        new(h.Views.Views, h.Views.Progress, h.Slice.Store, h.Slice.Held, h.Slice.Events, h.Slice.Callers, h.Slice.Clock);

    private static async Task<string> CreateBoard(GoldenHost host, (string Name, string Value)[] headers, string name, CancellationToken ct)
    {
        var created = await host.Http.Ask(Post("/sindri/boards", $$"""{"name":"{{name}}"}""", headers));
        Assert.Equal(HttpStatusCode.OK, created.Status);
        await ViewScenarios.CatchUp(host, ct);
        using var doc = JsonDocument.Parse(created.Body);
        return doc.RootElement.GetProperty("board").GetProperty("id").GetString()!;
    }
}
