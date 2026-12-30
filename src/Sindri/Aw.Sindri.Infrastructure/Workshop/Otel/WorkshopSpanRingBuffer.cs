using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Bounded thread-safe ring buffer holding pre-normalized <see cref="WorkshopSpan"/> entries.</summary>
internal sealed class WorkshopSpanRingBuffer
{
    internal const int DefaultCapacity = 2_000;

    private readonly WorkshopSpan?[] _slots;

    internal WorkshopSpanRingBuffer(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _slots = new WorkshopSpan?[capacity];
    }

    internal int Capacity => _slots.Length;

    internal int Count => _slots[0] is null ? throw new NotSupportedException("red: WorkshopSpanRingBuffer.Count not yet implemented") : 0;

    internal void Add(WorkshopSpan span)
    {
        ArgumentNullException.ThrowIfNull(span);
        _ = _slots.Length;
        throw new NotSupportedException("red: WorkshopSpanRingBuffer.Add not yet implemented");
    }

    internal void AddRange(IEnumerable<WorkshopSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        _ = _slots.Length;
        throw new NotSupportedException("red: WorkshopSpanRingBuffer.AddRange not yet implemented");
    }

    internal IReadOnlyList<WorkshopSpan> Snapshot()
    {
        _ = _slots.Length;
        throw new NotSupportedException("red: WorkshopSpanRingBuffer.Snapshot not yet implemented");
    }
}
