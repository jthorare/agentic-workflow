using System.Globalization;
using System.Runtime.CompilerServices;

namespace Aw.Sindri.Ui.Terminal;

/// <summary>
/// Times key to paint in the running app: from a key leaving a pane to the render of the next frame that pane got. Off unless
/// AW_SINDRI_TERMINAL_LATENCY names a file, which then gets one line per sample: its number, the surface and the milliseconds. It is never
/// given a key, a text or a pane's content. Meant for a driver that waits between keys, in a pane that echoes them.
/// </summary>
/// <param name="clock">Times the samples.</param>
/// <param name="write">Takes one line; null turns the probe off.</param>
internal sealed class TerminalLatency(TimeProvider clock, Action<string>? write)
{
    /// <summary>The variable that names the sample file.</summary>
    public const string PathVariable = "AW_SINDRI_TERMINAL_LATENCY";

    private readonly ConditionalWeakTable<TerminalGrid, StrongBox<long>> _waiting = [];
    private int _samples;

    /// <summary>The app's probe.</summary>
    public static TerminalLatency Shared { get; } = new(TimeProvider.System, To(Environment.GetEnvironmentVariable(PathVariable)));

    /// <summary>The time a key left, or null when the probe is off.</summary>
    /// <returns>The timestamp.</returns>
    public long? Stamp() => write is null ? null : clock.GetTimestamp();

    /// <summary>Marks the first frame after a key.</summary>
    /// <param name="grid">The frame's grid.</param>
    /// <param name="sent">The key's <see cref="Stamp"/>.</param>
    public void Framed(TerminalGrid grid, long sent) => _waiting.AddOrUpdate(grid, new StrongBox<long>(sent));

    /// <summary>Writes the sample of a marked grid, once.</summary>
    /// <param name="grid">The grid just rendered.</param>
    /// <param name="surface">Names where the pane sits; asked only when there is a sample.</param>
    public void Painted(TerminalGrid grid, Func<string> surface)
    {
        if (write is not null && _waiting.TryGetValue(grid, out var sent) && _waiting.Remove(grid))
        {
            var milliseconds = clock.GetElapsedTime(sent.Value).TotalMilliseconds;
            write(string.Create(CultureInfo.InvariantCulture, $"{++_samples} {surface()} {milliseconds:0.0}"));
        }
    }

    // why: appended on the pool so the probe adds nothing to the render it times
    private static Action<string>? To(string? path) =>
        string.IsNullOrEmpty(path) ? null : line => ThreadPool.QueueUserWorkItem(_ => Append(path, line));

    private static void Append(string path, string line)
    {
        lock (PathVariable)
        {
            File.AppendAllText(path, line + "\n");
        }
    }
}
