using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The last picture of the sessions seen last (<see cref="BoardHubViewModel"/>, continued; issue 5997): a card's terminal opens on its own, dimmed, while its socket connects.</summary>
internal sealed partial class BoardHubViewModel
{
    private const int KeptPictures = 8;

    private readonly List<(string Session, TerminalGrid Grid)> _lastPictures = [];

    // The pane still holds the screen of the card shown before, so a session never seen clears it.
    private void DrawLastPicture(TerminalViewViewModel terminal, string? session, Action<TerminalGrid?>? draw)
    {
        var at = _lastPictures.FindIndex(p => string.Equals(p.Session, session, StringComparison.Ordinal));
        draw?.Invoke(at < 0 ? null : _lastPictures[at].Grid);
        if (at >= 0)
        {
            terminal.ShowsLastPicture();
        }
    }

    private void DrawLive(string session, TerminalGrid grid, Action<TerminalGrid?>? draw)
    {
        _ = _lastPictures.RemoveAll(p => string.Equals(p.Session, session, StringComparison.Ordinal));
        _lastPictures.Add((session, grid));
        if (_lastPictures.Count > KeptPictures)
        {
            _lastPictures.RemoveAt(0);
        }

        draw?.Invoke(grid);
    }
}
