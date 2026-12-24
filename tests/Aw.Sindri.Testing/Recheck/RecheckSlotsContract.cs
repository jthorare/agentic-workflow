using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Recheck;
using Xunit;

namespace Aw.Sindri.Testing.Recheck;

/// <summary>
/// What every <see cref="IRecheckSlots"/> keeps (issue 5222, PR 14): an unknown key reads as empty, a replace from the slot
/// last read stores every field, a replace from any other slot stores nothing, and keys are kept apart.
/// </summary>
public abstract class RecheckSlotsContract
{
    private static readonly RecheckKey _key = RecheckKey.Pull(4242, 7);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A store. Every call on one test returns a store over the same data.</summary>
    /// <returns>The store.</returns>
    protected abstract IRecheckSlots Create();

    private static RecheckSlot Busy(RecheckKey key) =>
        new(key, 3, RecheckPhase.Collecting, MoreQueued: true, [RecheckDeliveryId.From("dlv-1"), RecheckDeliveryId.From("press-2")], CardVersion: 5);

    private static void Same(RecheckSlot expected, RecheckSlot actual)
    {
        Expect.Equal(expected.Key, actual.Key);
        Expect.Equal((expected.Generation, expected.Phase, expected.MoreQueued, expected.CardVersion), (actual.Generation, actual.Phase, actual.MoreQueued, actual.CardVersion));
        Expect.True(expected.Seen.SequenceEqual(actual.Seen));
    }

    [Fact]
    public async Task An_unknown_key_reads_as_an_empty_slot() => Same(RecheckSlot.Empty(_key), (await Create().Read(_key, Token)).Value);

    [Fact]
    public async Task A_replace_from_the_slot_last_read_stores_every_field()
    {
        var store = Create();
        var read = (await store.Read(_key, Token)).Value;

        var stored = await store.Replace(read, Busy(_key), Token);

        Expect.True(stored.Value);
        Same(Busy(_key), (await Create().Read(_key, Token)).Value);
    }

    [Fact]
    public async Task A_replace_from_any_other_slot_stores_nothing()
    {
        var store = Create();
        _ = await store.Replace(RecheckSlot.Empty(_key), Busy(_key), Token);

        var stale = await store.Replace(RecheckSlot.Empty(_key), RecheckFencing.Invalidate(Busy(_key)), Token);

        Expect.True(!stale.Value);
        Same(Busy(_key), (await store.Read(_key, Token)).Value);
    }

    [Fact]
    public async Task Keys_are_kept_apart()
    {
        var store = Create();
        var card = RecheckKey.CardPlan(BoardCardId.From("crd_1"));
        _ = await store.Replace(RecheckSlot.Empty(_key), Busy(_key), Token);

        Same(RecheckSlot.Empty(card), (await store.Read(card, Token)).Value);
    }
}
