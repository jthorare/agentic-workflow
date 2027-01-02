using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// The contract every <see cref="ICardAutomationGate"/> honours (boards spec REQ-9, BoardConcurrencyFixed.tla): automated work runs only on a card that is not hands-off, the
/// owner's write always runs, and one card has one holder at a time while another card is not held up.
/// </summary>
public abstract class CardAutomationGateContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh gate over no cards.</summary>
    /// <returns>The gate.</returns>
    protected abstract ValueTask<ICardAutomationGate> Create();

    /// <summary>Puts a card where the gate from <see cref="Create"/> reads it.</summary>
    /// <param name="name">A name that tells the case's cards apart.</param>
    /// <param name="handsOff">Whether the card is hands-off.</param>
    /// <returns>The card's id.</returns>
    protected abstract ValueTask<BoardCardId> Seed(string name, bool handsOff);

    /// <summary>The work gets the card the check read.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Automated_work_runs_on_a_card_that_is_not_hands_off_and_gets_the_card()
    {
        var gate = await Create();
        var card = await Seed("a", handsOff: false);

        var ran = await gate.Automated(card, static (row, _) => ValueTask.FromResult<Result<BoardCardId>>(row.Id), Token);

        Expect.True(ran.IsSuccess);
        Expect.Equal(card, ran.Value);
    }

    /// <summary>NoBabysitterLaunchWhenHandsOff, NoAutoMoveWhenHandsOff: the work of a hands-off card never runs.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Automated_work_on_a_hands_off_card_is_refused_with_snd_board_003_and_does_not_run()
    {
        var gate = await Create();
        var card = await Seed("a", handsOff: true);
        var ran = false;

        var refused = await gate.Automated(card, (_, _) =>
        {
            ran = true;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }, Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);
        Expect.True(!ran);
    }

    /// <summary>A card nobody recorded has no automation.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Automated_work_on_an_unknown_card_is_refused_with_snd_card_404()
    {
        var gate = await Create();

        var refused = await gate.Automated(BoardCardId.From("card-nobody-made"), static (_, _) => ValueTask.FromResult<Result<Unit>>(Unit.Value), Token);

        Expect.True(refused.IsError);
        Expect.Equal(SindriErrors.CardNotFound.Code, refused.Error.Code);
    }

    /// <summary>The owner may always write: turning hands-off back off is such a write.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_owner_write_runs_on_a_hands_off_card()
    {
        var gate = await Create();
        var card = await Seed("a", handsOff: true);

        var wrote = await gate.Owner(card, static _ => ValueTask.FromResult<Result<int>>(7), Token);

        Expect.True(wrote.IsSuccess);
        Expect.Equal(7, wrote.Value);
    }

    /// <summary>TypeOK (cardLock has one holder): an owner's write waits for the automated work in flight on its card, and another card's work does not wait.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task One_card_has_one_holder_at_a_time_and_another_card_is_not_held_up()
    {
        var gate = await Create();
        var card = await Seed("a", handsOff: false);
        var other = await Seed("b", handsOff: false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var orderLock = new Lock();

        var work = gate.Automated(card, async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            lock (orderLock)
            {
                order.Add("automated");
            }

            return Results.Success(Unit.Value);
        }, Token).AsTask();
        await entered.Task;
        var write = gate.Owner(card, _ =>
        {
            lock (orderLock)
            {
                order.Add("owner");
            }

            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        }, Token).AsTask();
        var elsewhere = await gate.Automated(other, static (_, _) => ValueTask.FromResult<Result<Unit>>(Unit.Value), Token);

        Expect.True(elsewhere.IsSuccess);
        Expect.True(!write.IsCompleted);
        release.SetResult();
        Expect.True((await work).IsSuccess);
        Expect.True((await write).IsSuccess);
        Expect.Sequence(["automated", "owner"], order);
    }

    /// <summary>A refusal and a failed write give the lock back.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task The_lock_is_free_again_after_work_that_failed()
    {
        var gate = await Create();
        var card = await Seed("a", handsOff: false);

        var failed = await gate.Automated(card, static (_, _) => ValueTask.FromResult<Result<Unit>>(SindriErrors.InvalidInput.With("no")), Token);
        var after = await gate.Owner(card, static _ => ValueTask.FromResult<Result<Unit>>(Unit.Value), Token);

        Expect.True(failed.IsError);
        Expect.True(after.IsSuccess);
    }
}
