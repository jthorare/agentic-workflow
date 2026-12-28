#pragma warning disable CS9113, CA1822, MA0041 // why: a stub until the tests go green

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>
/// Writes of typed text that wait up to half a second, so a keystroke doesn't wait for the disk. The timer's thread makes them, off the UI thread, and one write
/// runs at a time, so an older text never lands on a newer one. Whoever must know that the text is kept calls <see cref="Flush"/> or <see cref="Now"/>.
/// </summary>
#pragma warning disable CA1001 // why: Flush disposes the timer, and the timer ends in Flush
internal sealed class LateWrites(TimeProvider clock)
#pragma warning restore CA1001
{
    /// <summary>Makes a write within half a second. A later one of the same place takes its turn.</summary>
    /// <param name="place">What is written.</param>
    /// <param name="write">Writes it; it runs on any thread.</param>
    internal void Later(string place, Action write) => throw new NotSupportedException();

    /// <summary>Writes before it returns, and drops what still waited for the same place.</summary>
    /// <param name="place">What is written.</param>
    /// <param name="write">Writes it.</param>
    internal void Now(string place, Action write) => throw new NotSupportedException();

    /// <summary>Makes everything that waits, before it returns.</summary>
    internal void Flush() => throw new NotSupportedException();
}
