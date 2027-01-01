using Aw.Sindri.Ui.Phone.Terminal;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>A pane that left the screen a moment ago. Its terminal goes on streaming, so that coming back shows its last picture at once.</summary>
/// <param name="session">The session's ref.</param>
/// <param name="terminal">Its terminal, still open.</param>
/// <param name="pane">What the screen showed it with.</param>
internal sealed class WarmPane(string session, IWallTerminal terminal, WallPane pane) : IDisposable
{
    private readonly CancellationTokenSource _taken = new();

    /// <summary>Gets the session's ref.</summary>
    internal string Session { get; } = session;

    /// <summary>Gets the terminal.</summary>
    internal IWallTerminal Terminal { get; } = terminal;

    /// <summary>Gets the pane.</summary>
    internal WallPane Pane { get; } = pane;

    /// <summary>Gets what ends the wait for its time to be up.</summary>
    internal CancellationToken Taken => _taken.Token;

    /// <summary>Ends the wait. The terminal stays open: who takes the pane out of the pool owns it.</summary>
    public void Dispose()
    {
        _taken.Cancel();
        _taken.Dispose();
    }
}
