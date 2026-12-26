namespace Aw.Sindri.Core.Launches;

/// <summary>How a session reference names a launched agent: a card's links, a reply and a terminal's file use the same rule.</summary>
public static class LaunchReference
{
    /// <summary>The id of a reference written '&lt;agent&gt;/&lt;id&gt;', '&lt;agent&gt;:&lt;id&gt;' or as the id alone.</summary>
    /// <param name="reference">The reference.</param>
    /// <returns>The id.</returns>
    public static string Session(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return reference[(reference.LastIndexOfAny(['/', ':']) + 1)..];
    }

    /// <summary>Whether one of the ids is the launch's: its session's name, or a session id it has.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="names">The names.</param>
    /// <returns>True when one names it.</returns>
    public static bool Names(LaunchRow launch, IReadOnlySet<string> names)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(names);
        return names.Contains(Launch.LaunchSessionName.For(launch.Id))
            || (launch.SessionId is { } known && names.Contains(known.Value))
            || (launch.ReportedSessionId is { } reported && names.Contains(reported.Value));
    }
}
