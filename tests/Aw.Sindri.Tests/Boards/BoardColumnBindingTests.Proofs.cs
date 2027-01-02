using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class BoardColumnBindingTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_paired_phone_can_change_auto_move_but_not_proof_settings()
    {
        var rig = await Rig.Start();
        var service = new SetBoardSettingsService(rig.Bindings, rig.Harness.Boards.Slice.Callers);
        var board = BoardCardsHarness.Bugs.Value;
        using var phone = Phone(rig)();

        Assert.True((await service.Handle(new SetBoardSettingsRequest(board, AutoMove: true), Token)).IsSuccess);
        Assert.Equal("SND-AUTH-002", (await service.Handle(new SetBoardSettingsRequest(board, AutoMergeProven: true), Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Only_the_owner_can_set_proof_policy_and_auto_move_preserves_it()
    {
        var rig = await Rig.Start();
        var boards = rig.Harness.Boards;
        var service = new SetBoardSettingsService(rig.Bindings, boards.Slice.Callers);
        var board = BoardCardsHarness.Bugs;
        var runner = new ProofRunnerConfig(["check", "--all"], ProofRunnerMode.CliStdout);
        var policy = new BoardClosePolicy(RequireSweeps: true);
        var settings = new SetBoardSettingsRequest(board.Value, AutoMergeProven: true, ClosePolicy: policy, ProofRunner: runner);
        using (boards.Human())
        {
            Assert.True((await service.Handle(settings, Token)).IsSuccess);
            Assert.True((await service.Handle(settings with { ProofRunner = runner with { TimeoutSeconds = 901 } }, Token)).IsError);
        }

        // Older projectors require a boolean autoMove even on a proof-only change.
        var recorded = boards.Slice.Store.Events.Last(static e => e.Envelope.Type == EventTypes.BoardSettingsUpdated);
        Assert.False(boards.Slice.Events.Payload<BoardSettingsUpdated>(recorded).Value.AutoMove);
        await rig.CatchUp();
        using (boards.Session())
        {
            Assert.True((await service.Handle(new SetBoardSettingsRequest(board.Value, AutoMove: true), Token)).IsSuccess);
            Assert.Equal("SND-AUTH-002", (await service.Handle(new SetBoardSettingsRequest(board.Value, AutoMergeProven: false), Token)).Error.Code);
            Assert.Equal("SND-AUTH-002", (await service.Handle(new SetBoardSettingsRequest(board.Value, ProofRunner: runner), Token)).Error.Code);
        }

        using (boards.Mate())
        {
            Assert.Equal("SND-AUTH-002", (await service.Handle(new SetBoardSettingsRequest(board.Value, ClosePolicy: policy), Token)).Error.Code);
        }

        await rig.Harness.Rebuild();
        var row = (await boards.Views.Views.Get<BoardRow>(ViewNames.Boards, board.Value, Token)).Value!;
        Assert.True(row.AutoMove && row.AutoMergeProven);
        Assert.Equal(policy, row.ClosePolicy);
        Assert.Equivalent(runner, row.ProofRunner, strict: true);
    }
}
