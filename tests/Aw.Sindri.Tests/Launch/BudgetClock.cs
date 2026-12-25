using System.Collections.Concurrent;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A fake clock that knows which call budgets run, so a test moves it only while a call waits for one.</summary>
internal sealed class BudgetClock : FakeTimeProvider
{
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(5);   // the control client's, per call
    private readonly ConcurrentDictionary<Budget, bool> _running = new();

    /// <summary>Gets the call budgets that run now.</summary>
    public IReadOnlyCollection<object> Running => [.. _running.Keys];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        if (dueTime != _budget)
        {
            return timer;
        }

        var budget = new Budget(timer, _running);
        _ = _running.TryAdd(budget, value: true);
        return budget;
    }

    private sealed class Budget(ITimer timer, ConcurrentDictionary<Budget, bool> running) : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

        public void Dispose()
        {
            _ = running.TryRemove(this, out _);
            timer.Dispose();
        }

        public ValueTask DisposeAsync()
        {
            _ = running.TryRemove(this, out _);
            return timer.DisposeAsync();
        }
    }
}
