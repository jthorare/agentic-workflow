using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>A cover that writes down what was done to it, and a screen that refreshes when the test says so.</summary>
internal sealed class FakeCoverSurface : ICoverSurface
{
    private TaskCompletionSource _tick = new();

    /// <summary>Gets what happened, in order. A test adds its own steps to it.</summary>
    internal List<string> Log { get; } = [];

    internal bool IsUp { get; private set; }

    internal int TicksAsked { get; private set; }

    public void EndEditing() => Log.Add("end editing");

    public void Raise()
    {
        Log.Add("raise");
        IsUp = true;
    }

    public void Lower()
    {
        Log.Add("lower");
        IsUp = false;
    }

    public Task NextTick()
    {
        TicksAsked++;
        return _tick.Task;
    }

    internal void Tick()
    {
        var tick = _tick;
        _tick = new TaskCompletionSource();
        tick.SetResult();
    }
}
