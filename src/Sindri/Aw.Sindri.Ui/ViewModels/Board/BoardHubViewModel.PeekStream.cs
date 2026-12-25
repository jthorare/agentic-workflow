using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The inline peek's socket (<see cref="BoardHubViewModel"/>, continued).</summary>
internal sealed partial class BoardHubViewModel
{
    private string? _peekDial;

    private void StartPeekSession(BoardCardViewModel card)
    {
        _peekDial = string.IsNullOrWhiteSpace(card.PrimarySessionId) ? null : card.PrimarySessionId;
        DialPeek();
    }

    // why: a retry asks the server about the session the peek shows, also when the card no longer lists it (#6438)
    private void DialPeek()
    {
        StopPeekSession();
        if (_connector is null || _url is not { } api || _peekDial is not { } key)
        {
            return;
        }

        var (provider, sessionId) = SplitSessionRef(key);

#pragma warning disable CA2000 // StopPeekSession cancels and disposes _peekSessionEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _peekSessionEnds = ends;
        var session = new TerminalSession(_connector, PeekTerminal, grid => DrawLive(key, grid, DrawPeekFrame));
        _peekSession = session;
        _ = TerminalSocketOps.Pump(session, new TerminalOpen(api, provider, sessionId, PeekDefaultCols, PeekDefaultRows), ends.Token, () => ClearPeekSession(session));
    }
}
