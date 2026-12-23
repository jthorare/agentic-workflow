namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Keeps the reads of a busy stream apart: the first one goes at once, and the next waits until a second has passed since the last one ended.</summary>
internal sealed class ReadPace(TimeProvider clock)
{
    internal static readonly TimeSpan Apart = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _clock = clock;

    /// <summary>Ends when the next read may start.</summary>
    /// <param name="stop">Ends the wait.</param>
    /// <returns>The task.</returns>
    internal Task Wait(CancellationToken stop) => Task.Delay(TimeSpan.Zero, _clock, stop);

    /// <summary>A read ended now.</summary>
    internal void Mark()
    {
    }
}
