using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The Rex Wall restore slice (issue 5537): reads the recorded origins from the ledger, undoes them through the port, and remembers what came back.</summary>
public sealed class RestoreRexWallServiceTests
{
    private static readonly RexWallMove _a = new("blk-a", "sess-1", "win-a", "sess-wall");
    private static readonly RexWallMove _b = new("blk-b", "sess-2", "win-b", "sess-wall");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_restore_undoes_the_recorded_moves_and_a_second_one_asks_only_for_what_stayed()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        var audit = new BoardWallAudit(h.Slice.Callers, h.Slice.Held, h.Slice.Store, h.Slice.Events);
        _ = await audit.Record(new WallAuditEntry("brd-1", RexWallOutstanding.MovingCode, 0, 0, [_a, _b]), Token);
        _ = await audit.Record(new WallAuditEntry("brd-1", "ok", 2, 0, [_a]), Token);
        var port = new FakePort(restoreOnly: "blk-a");
        var service = new RestoreRexWallService(h.Slice.Callers, new RexWallMoveLog(h.Slice.Store, h.Slice.Events), port, audit);

        var first = await service.Handle(new RestoreRexWallRequest("brd-1"), Token);
        var second = await service.Handle(new RestoreRexWallRequest("brd-1"), Token);

        Assert.Equal(["blk-a"], first.Value.Restored);
        Assert.Equal("blk-b: stuck", Assert.Single(first.Value.Failed));
        Assert.Equal([["blk-a", "blk-b"], ["blk-b"]], port.Asked);
        Assert.Empty(second.Value.Restored);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Moves_recorded_for_another_board_are_not_restored()
    {
        var h = await BoardsHarness.Start();
        using var human = h.Human();
        var audit = new BoardWallAudit(h.Slice.Callers, h.Slice.Held, h.Slice.Store, h.Slice.Events);
        _ = await audit.Record(new WallAuditEntry("brd-2", "ok", 1, 0, [_a]), Token);
        var port = new FakePort(restoreOnly: "blk-a");

        var result = await new RestoreRexWallService(h.Slice.Callers, new RexWallMoveLog(h.Slice.Store, h.Slice.Events), port, audit).Handle(new RestoreRexWallRequest("brd-1"), Token);

        Assert.Empty(result.Value.Restored);
        Assert.Empty(port.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launched_session_is_refused_before_anything_moves()
    {
        var h = await BoardsHarness.Start();
        using var session = h.Session();
        var audit = new BoardWallAudit(h.Slice.Callers, h.Slice.Held, h.Slice.Store, h.Slice.Events);
        var port = new FakePort(restoreOnly: "blk-a");

        var result = await new RestoreRexWallService(h.Slice.Callers, new RexWallMoveLog(h.Slice.Store, h.Slice.Events), port, audit).Handle(new RestoreRexWallRequest("brd-1"), Token);

        Assert.True(result.IsError);
        Assert.Equal(SindriErrors.AuthRefused.Code, result.Error.Code);
        Assert.Empty(port.Asked);
    }

    private sealed class FakePort(string restoreOnly) : IRexWallRestore
    {
        internal List<string[]> Asked { get; } = [];

        public ValueTask<Result<RexWallRestoreOutcome>> Restore(IReadOnlyList<RexWallMove> moves, CancellationToken cancellationToken)
        {
            Asked.Add([.. moves.Select(static m => m.Block)]);
            return ValueTask.FromResult<Result<RexWallRestoreOutcome>>(new RexWallRestoreOutcome(
                [.. moves.Where(m => m.Block == restoreOnly)],
                [.. moves.Where(m => m.Block != restoreOnly).Select(static m => new RexWallRestoreFailure(m, "stuck"))]));
        }
    }
}
