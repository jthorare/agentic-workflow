using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Bounded thread-safe circular buffer holding pre-normalized <see cref="WorkshopSpan"/> entries.</summary>
internal sealed class WorkshopSpanRingBuffer
{
    internal const int DefaultCapacity = 2_000;

    private readonly Lock _gate = new();
    private readonly WorkshopSpan[] _slots;
    private int _head;
    private int _count;

    internal WorkshopSpanRingBuffer(int capacity = DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _slots = new WorkshopSpan[capacity];
    }

    internal int Capacity => _slots.Length;

    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _count;
            }
        }
    }

    internal void Add(WorkshopSpan span)
    {
        ArgumentNullException.ThrowIfNull(span);
        lock (_gate)
        {
            WriteLocked(span);
        }
    }

    internal void AddRange(IEnumerable<WorkshopSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        lock (_gate)
        {
            foreach (var span in spans)
            {
                ArgumentNullException.ThrowIfNull(span);
                WriteLocked(span);
            }
        }
    }

    internal IReadOnlyList<WorkshopSpan> Snapshot()
    {
        lock (_gate)
        {
            if (_count == 0)
            {
                return [];
            }

            var result = new WorkshopSpan[_count];
            for (var i = 0; i < _count; i++)
            {
                result[i] = _slots[(_head + i) % _slots.Length];
            }

            return result;
        }
    }

    private void WriteLocked(WorkshopSpan span)
    {
        if (_count == _slots.Length)
        {
            _slots[_head] = span;
            _head = (_head + 1) % _slots.Length;
            return;
        }

        _slots[(_head + _count) % _slots.Length] = span;
        _count++;
    }
}
