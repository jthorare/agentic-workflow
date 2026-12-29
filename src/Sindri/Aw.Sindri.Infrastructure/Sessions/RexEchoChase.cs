namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The looks after a key. Rex does not say when a block writes, and the capture right after a key often runs before the program drew the echo; without these the echo waits for the
/// next calm tick (issue 5742). All looks run, also when the screen changed: a spinner or the echo of the key before changes it too. A new key starts them over, so a pane has one row of looks.
/// </summary>
internal sealed class RexEchoChase
{
    // milliseconds, each from the capture before. The first two are only worth it over the kept connection, where a look takes about a millisecond and not a process.
    private static readonly int[] _waits = [3, 8, 15, 35, 70, 140];
    private const int FirstWithProcesses = 2;
    private int _key;
    private int _step = _waits.Length;

    /// <summary>The wait before the next look, or null for the calm rhythm.</summary>
    /// <param name="key">The number of keys typed when the capture that just ended began.</param>
    /// <param name="connected">True while the pane has the kept connection.</param>
    /// <returns>The wait, or null.</returns>
    internal TimeSpan? After(int key, bool connected)
    {
        if (key != _key)
        {
            (_key, _step) = (key, connected ? 0 : FirstWithProcesses);
        }

        return _step < _waits.Length ? TimeSpan.FromMilliseconds(_waits[_step++]) : null;
    }
}
