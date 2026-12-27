namespace Aw.Sindri.Infrastructure.Notifications;

/// <summary>Whether macOS notifications are off for terminal-notifier, from how its last run ended: the notifier records it and 'sindri doctor' reads it.</summary>
internal sealed class BannerRefusals
{
    /// <summary>terminal-notifier's exit code when macOS has notifications turned off for it.</summary>
    private const int TurnedOff = 3;

    private int _off;

    /// <summary>Whether the last run that said so found notifications off.</summary>
    public bool Off => Volatile.Read(ref _off) == 1;

    /// <summary>Takes a run's exit code; any code but 0 and 3 says nothing about the setting.</summary>
    /// <param name="exitCode">The exit code; null when the program did not finish.</param>
    /// <returns>True when this run is the first to find them off, so it is worth a warning.</returns>
    public bool Record(int? exitCode)
    {
        if (exitCode is not (0 or TurnedOff))
        {
            return false;
        }

        var off = exitCode is TurnedOff;
        var before = Interlocked.Exchange(ref _off, off ? 1 : 0);
        return off && before == 0;
    }
}
