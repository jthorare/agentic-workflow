using Aw.Kernel;
using Aw.Sindri.Core.Reviews.Recheck;

namespace Aw.Sindri.Testing.Recheck;

/// <summary>In-memory <see cref="IRecheckSlots"/>: a replace stores only when the stored slot still equals the expected one.</summary>
public sealed class FakeRecheckSlots : IRecheckSlots
{
    private readonly Dictionary<RecheckKey, RecheckSlot> _slots = [];

    /// <summary>Gets or sets a slot another writer stores just before the next replace, to model a race.</summary>
    public RecheckSlot? RaceWith { get; set; }

    /// <summary>Stores a slot directly.</summary>
    /// <param name="slot">The slot.</param>
    public void Seed(RecheckSlot slot) => _slots[slot.Key] = slot;

    /// <inheritdoc/>
    public ValueTask<Result<RecheckSlot>> Read(RecheckKey key, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success(_slots.TryGetValue(key, out var slot) ? slot : RecheckSlot.Empty(key)));

    /// <inheritdoc/>
    public ValueTask<Result<bool>> Replace(RecheckSlot expected, RecheckSlot next, CancellationToken cancellationToken)
    {
        if (RaceWith is { } raced)
        {
            _slots[raced.Key] = raced;
            RaceWith = null;
        }

        var stored = _slots.TryGetValue(expected.Key, out var slot) ? slot : RecheckSlot.Empty(expected.Key);
        if (!Same(stored, expected))
        {
            return ValueTask.FromResult(Results.Success(value: false));
        }

        _slots[next.Key] = next;
        return ValueTask.FromResult(Results.Success(value: true));
    }

    private static bool Same(RecheckSlot a, RecheckSlot b) =>
        a.Generation == b.Generation && a.Phase == b.Phase && a.MoreQueued == b.MoreQueued && a.CardVersion == b.CardVersion && a.Seen.SequenceEqual(b.Seen);
}
