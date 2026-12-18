using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// Contract every <see cref="IBoardBindingDispatcher"/> honours:
/// matching transitions dispatch once and dedupe exact repeats, hands-off cards skip transitions cleanly while refusing automated outcome moves with <c language="text">SND-BOARD-003</c>,
/// and failed outcomes never auto-move cards.
/// </summary>
public abstract class BoardBindingDispatcherContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a fresh subject with one active enter binding on <c language="text">In Progress</c>, one non-hands-off card already in <c language="text">In Progress</c>, and one hands-off card.</summary>
    /// <returns>The subject, active card, hands-off card, and binding id.</returns>
    protected abstract ValueTask<(IBoardBindingDispatcher Dispatcher, BoardCardRow ActiveCard, BoardCardRow HandsOffCard, BoardBindingId Binding)> Create(bool autoMove = false);

    /// <summary>A matching transition starts a run once and deduplicates an identical repeat.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Matching_transition_dispatches_once_and_dedupes_identical_repeat()
    {
        var (dispatcher, card, _, _) = await Create();
        var transition = new BoardBindingTransition(card.Id, card.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");

        var first = await dispatcher.DispatchTransition(transition, Token);
        var repeat = await dispatcher.DispatchTransition(transition, Token);

        Expect.True(first.IsSuccess);
        Expect.Equal(1, first.Value.Count);
        Expect.True(repeat.IsSuccess);
        Expect.Equal(0, repeat.Value.Count);
    }

    /// <summary>A hands-off card skips bound workflows on transition without failing the caller, and refuses automated outcome moves with SND-BOARD-003.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Hands_off_card_skips_transition_dispatch_and_refuses_outcome_move()
    {
        var (dispatcher, _, handsOff, binding) = await Create(autoMove: true);
        var transition = new BoardBindingTransition(handsOff.Id, handsOff.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");

        var dispatched = await dispatcher.DispatchTransition(transition, Token);
        var outcome = await dispatcher.ApplyOutcome(handsOff.Id, binding, succeeded: true, Token);

        Expect.True(dispatched.IsSuccess);
        Expect.Equal(0, dispatched.Value.Count);
        Expect.True(outcome.IsError);
        Expect.Equal(SindriErrors.CardHandsOff.Code, outcome.Error.Code);
    }

    /// <summary>Failed outcomes never move a card, and succeeded outcomes move only when AutoMove is enabled.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Failed_outcome_never_moves_and_succeeded_outcome_honours_auto_move()
    {
        var (offDispatcher, cardOff, _, bindingOff) = await Create(autoMove: false);
        var offResult = await offDispatcher.ApplyOutcome(cardOff.Id, bindingOff, succeeded: true, Token);
        Expect.True(offResult.IsSuccess);
        Expect.True(!offResult.Value);

        var (onDispatcher, cardOn, _, bindingOn) = await Create(autoMove: true);
        var failedResult = await onDispatcher.ApplyOutcome(cardOn.Id, bindingOn, succeeded: false, Token);
        var okResult = await onDispatcher.ApplyOutcome(cardOn.Id, bindingOn, succeeded: true, Token);
        Expect.True(failedResult.IsSuccess);
        Expect.True(!failedResult.Value);
        Expect.True(okResult.IsSuccess);
        Expect.True(okResult.Value);
    }
}
