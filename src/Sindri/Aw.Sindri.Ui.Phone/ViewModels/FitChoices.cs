namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The sessions a person asked "Fit to phone" for, each of one computer, so that the next terminal of a session starts as the last one was left. Only in
/// memory: an app that starts again has none.
/// </summary>
internal sealed class FitChoices
{
    private readonly HashSet<(string Computer, WallTarget Session)> _on = [];

    /// <summary>Says whether the next terminal of a session starts fitted.</summary>
    /// <param name="computer">The computer's id.</param>
    /// <param name="session">The session on it.</param>
    /// <returns>True when it was left on.</returns>
    internal bool IsOn(string computer, WallTarget session) => _on.Contains((computer, session));

    /// <summary>Keeps how a session was left; off forgets it.</summary>
    /// <param name="computer">The computer's id.</param>
    /// <param name="session">The session on it.</param>
    /// <param name="on">Whether it is fitted to the phone.</param>
    internal void Set(string computer, WallTarget session, bool on) => _ = on ? _on.Add((computer, session)) : _on.Remove((computer, session));
}
