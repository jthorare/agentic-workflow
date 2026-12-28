using System.Collections.Concurrent;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Records how long each pause is when the code begins it.</summary>
internal sealed class PauseClock() : FakeTimeProvider(KnownInstants.Epoch)
{
    internal ConcurrentQueue<TimeSpan> Pauses { get; } = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        Pauses.Enqueue(dueTime);
        return timer;
    }
}
