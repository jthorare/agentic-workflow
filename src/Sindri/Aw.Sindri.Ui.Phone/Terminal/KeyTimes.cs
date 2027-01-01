using System.Globalization;
using Aw.Sindri.Ui.Terminal;

namespace Aw.Sindri.Ui.Phone.Terminal;

/// <summary>
/// Times one terminal's keys for the key-to-paint probe (<see cref="TerminalLatency"/>): from a key leaving to the next picture, which the pane
/// then times to its paint. One key waits at a time. It is never given what was typed or what a picture holds. Off while the probe is off.
/// The next picture of any kind answers the key, also one that other output made, so only a quiet pane gives true times. The paint's time ends
/// when the pane's Render has recorded its draw commands, which is before the compositor puts them on the glass.
/// </summary>
/// <param name="latency">Times the paint.</param>
/// <param name="clock">Times the picture; the same clock as the probe's.</param>
/// <param name="arrived">Takes the milliseconds from a key to its picture, one line each.</param>
internal sealed class KeyTimes(TerminalLatency latency, TimeProvider clock, Action<string> arrived)
{
    private static readonly TimeSpan _givenUpAfter = TimeSpan.FromSeconds(5);
    private static readonly Lock _file = new();
    private long? _sent;

    /// <summary>The app's: the pictures' times go to the probe's file with ".frame" after its name.</summary>
    /// <returns>A new one for one terminal.</returns>
    internal static KeyTimes App()
    {
        var path = Environment.GetEnvironmentVariable(TerminalLatency.PathVariable) + ".frame";
        return new(TerminalLatency.Shared, TimeProvider.System, line => ThreadPool.QueueUserWorkItem(_ => Append(path, line)));
    }

    /// <summary>A key, or a text, is about to go out.</summary>
    internal void Typed()
    {
        if (_sent is not { } waiting || clock.GetElapsedTime(waiting) >= _givenUpAfter)
        {
            _sent = latency.Stamp();   // null while the probe is off
        }
    }

    /// <summary>A picture came and is about to be drawn.</summary>
    /// <param name="grid">The picture.</param>
    internal void Drawn(TerminalGrid grid)
    {
        if (_sent is not { } sent)
        {
            return;
        }

        _sent = null;
        latency.Framed(grid, sent);
        arrived(clock.GetElapsedTime(sent).TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture));
    }

    /// <summary>The link is gone: a waiting key gets no picture.</summary>
    internal void Forget() => _sent = null;

    private static void Append(string path, string line)
    {
        lock (_file)
        {
            File.AppendAllText(path, line + "\n");
        }
    }
}
