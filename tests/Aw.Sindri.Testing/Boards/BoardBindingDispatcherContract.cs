using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// Contract every <see cref="IBoardBindingDispatcher"/> honours:
/// matching transitions dispatch once and dedupe exact repeats, and hands-off cards skip transitions cleanly.
/// </summary>
public abstract class BoardBindingDispatcherContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a fresh subject with one active enter binding on <c language="text">In Progress</c>, one non-hands-off card already in <c language="text">In Progress</c>, and one hands-off card.</summary>
    /// <returns>The subject, active card and hands-off card.</returns>
    protected abstract ValueTask<(IBoardBindingDispatcher Dispatcher, BoardCardRow ActiveCard, BoardCardRow HandsOffCard)> Create();

    /// <summary>A matching transition starts a run once and deduplicates an identical repeat.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Matching_transition_dispatches_once_and_dedupes_identical_repeat()
    {
        var (dispatcher, card, _) = await Create();
        var transition = new BoardBindingTransition(card.Id, card.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");

        var first = await dispatcher.DispatchTransition(transition, Token);
        var repeat = await dispatcher.DispatchTransition(transition, Token);

        Expect.True(first.IsSuccess);
        Expect.Equal(1, first.Value.Count);
        Expect.True(repeat.IsSuccess);
        Expect.Equal(0, repeat.Value.Count);
    }

    /// <summary>A hands-off card skips bound workflows on transition without failing the caller.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Hands_off_card_skips_transition_dispatch()
    {
        var (dispatcher, _, handsOff) = await Create();
        var transition = new BoardBindingTransition(handsOff.Id, handsOff.Version, BoardBindingRules.EventEnter, "To Do", "In Progress");

        var dispatched = await dispatcher.DispatchTransition(transition, Token);

        Expect.True(dispatched.IsSuccess);
        Expect.Equal(0, dispatched.Value.Count);
    }
}
