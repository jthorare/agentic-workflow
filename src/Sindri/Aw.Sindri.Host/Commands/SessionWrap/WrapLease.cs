using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Host.Commands.SessionWrap;

/// <summary>
/// The wrap's lease: it runs out after <see cref="LaunchRules.Lease"/> without contact, that is with no heartbeat counted and no control plane answering a ping. The silence is added up beat by beat and no beat counts for more than
/// <see cref="LaunchRules.SweepGap"/>, so a machine that slept for hours is not taken for a control plane that was away that long.
/// </summary>
/// <param name="clock">The time the beats run on.</param>
internal sealed class WrapLease(TimeProvider clock)
{
    private DateTimeOffset _last = clock.GetUtcNow();
    private TimeSpan _silent;

    /// <summary>Whether this wrap runs in a sandbox: there the launcher puts the secret file into the session home, which is the wrap's Sindri home.</summary>
    /// <param name="secretFile">AW_SINDRI_LAUNCH_SECRET_FILE, when set.</param>
    /// <param name="home">The wrap's Sindri home.</param>
    /// <returns>True for a confined session.</returns>
    internal static bool Confined(string? secretFile, string home) =>
        secretFile is { Length: > 0 } && string.Equals(Path.GetDirectoryName(secretFile), Path.TrimEndingDirectorySeparator(home), StringComparison.Ordinal);

    /// <summary>Notes one heartbeat.</summary>
    /// <param name="answered">Whether the control plane answered it.</param>
    /// <returns>True when the lease has run out.</returns>
    internal bool Expired(bool answered)
    {
        var now = clock.GetUtcNow();
        var gap = now > _last ? now - _last : TimeSpan.Zero;   // a clock set back takes no silence away
        _last = now;
        _silent = answered ? TimeSpan.Zero : _silent + (gap < LaunchRules.SweepGap ? gap : LaunchRules.SweepGap);
        return _silent >= LaunchRules.Lease;
    }
}
