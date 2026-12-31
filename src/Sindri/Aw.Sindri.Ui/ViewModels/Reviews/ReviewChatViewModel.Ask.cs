using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Ask another board's agent (<see cref="ReviewChatViewModel"/>, continued; #5525 R3): the pick lists the live agents of every board, read through Sindri's board API (the same boards and cards the
/// board_list, board_get and board_card_get tools serve). Ask opens that agent's terminal socket, pastes the question with Enter, and shows the last lines of its screen as they change.
/// </summary>
internal sealed partial class ReviewChatViewModel
{
    private const int MaxBoards = 8;
    private const int MaxTargets = 40;
    private const int AnswerRows = 14;

    private CancellationTokenSource? _askEnds;

    /// <summary>The live agents of the boards, "Board / card" each.</summary>
    public ObservableCollection<ReviewAskTarget> AskTargets { get; } = [];

    /// <summary>The agent the question goes to.</summary>
    public ReviewAskTarget? SelectedAsk
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(CanAsk));
        }
    }

    /// <summary>The question.</summary>
    public string AskText
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanAsk));
        }
    } = string.Empty;

    /// <summary>True when the ask panel is open.</summary>
    public bool IsAskOpen { get; private set => Set(ref field, value); }

    /// <summary>The words under the panel: no live agent, or where the question went.</summary>
    public string AskStatus { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The last lines of the asked agent's screen; empty until an ask.</summary>
    public string AskAnswer { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when Ask can be pressed: an agent picked and a question typed.</summary>
    public bool CanAsk => SelectedAsk is not null && !string.IsNullOrWhiteSpace(AskText) && _connector is not null;

    /// <summary>Opens or closes the ask panel; opening reads the boards.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>When the pick is filled.</returns>
    internal async Task ToggleAsk(CancellationToken cancellationToken)
    {
        IsAskOpen = !IsAskOpen;
        if (IsAskOpen)
        {
            await LoadAskTargets(cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Reads the boards and lists the agents running on their cards, except this PR's own chat.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>When the pick is filled.</returns>
    internal async Task LoadAskTargets(CancellationToken cancellationToken)
    {
        AskTargets.Clear();
        foreach (var target in (_url is { } api ? await ReadAskTargets(api, cancellationToken).ConfigureAwait(true) : []).Take(MaxTargets))
        {
            AskTargets.Add(target);
        }

        AskStatus = AskTargets.Count == 0 ? Labels.ReviewAskNone : string.Empty;
    }

    private async Task<List<ReviewAskTarget>> ReadAskTargets(Uri api, CancellationToken cancellationToken)
    {
        var found = new List<ReviewAskTarget>();
        var list = await _api.ListBoards(api, cancellationToken).ConfigureAwait(true);
        var own = _sessions.TryGetValue(Key, out var mine) ? mine.Id : string.Empty;
        foreach (var board in list.IsSuccess ? (list.Value.Boards ?? []).Take(MaxBoards) : [])
        {
            var read = await _api.GetBoard(api, board.Id, cancellationToken).ConfigureAwait(true);
            found.AddRange(read.IsSuccess ? TargetsOf(board.Name, read.Value.Board?.Cards ?? [], own) : []);
        }

        return found;
    }

    /// <summary>Ask: the question goes to the picked agent as a paste and Enter. The box empties; the answer area follows the agent's screen.</summary>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>When the question went or was refused.</returns>
    internal async Task Ask(CancellationToken cancellationToken)
    {
        if (!CanAsk || SelectedAsk is not { } target || _url is not { } api || _connector is null)
        {
            return;
        }

        StopAsk();
#pragma warning disable CA2000 // StopAsk cancels and disposes _askEnds
        var ends = new CancellationTokenSource();
#pragma warning restore CA2000
        _askEnds = ends;
        var view = new TerminalViewViewModel(TimeProvider.System, OperatingSystem.IsMacOS());
        var socket = new TerminalSession(_connector, view, ShowAnswer);
        _ = TerminalSocketOps.Pump(socket, new TerminalOpen(api, target.Provider, target.Id, DefaultCols, DefaultRows), ends.Token);
        var fate = await socket.SendPaste(AskText.Trim(), cancellationToken).ConfigureAwait(true);
        if (fate is TerminalKeyFate.Sent or TerminalKeyFate.Queued)
        {
            _ = await socket.SendKey("Enter", text: null, cancellationToken).ConfigureAwait(true);
            (AskText, AskStatus) = (string.Empty, Labels.ReviewAskSent(target.Name));
        }
        else
        {
            AskStatus = Labels.ReviewAskNotSent(target.Name);
        }
    }

    // Every session linked to a card, "Board / card"; the PR's own chat session is left out.
    private static IEnumerable<ReviewAskTarget> TargetsOf(string board, IReadOnlyList<Aw.Sindri.Contracts.Boards.BoardCardView> cards, string own) =>
        cards.SelectMany(card => (card.Sessions ?? []).Where(s => own.Length == 0 || !s.EndsWith(own, StringComparison.Ordinal)).Select(s => Target(s, board + " / " + card.Card.Title)));

    private static ReviewAskTarget Target(string session, string name)
    {
        var slash = session.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && slash < session.Length - 1 ? new ReviewAskTarget(session[..slash], session[(slash + 1)..], name) : new ReviewAskTarget("claude-code", session, name);
    }

    // The last AnswerRows non-blank rows of the asked agent's screen, trimmed on the right.
    private void ShowAnswer(TerminalGrid grid)
    {
        var rows = new List<string>();
        for (var row = grid.Rows - 1; row >= 0 && rows.Count < AnswerRows; row--)
        {
            if (grid.RowText(row).TrimEnd() is { Length: > 0 } text)
            {
                rows.Add(text);
            }
        }

        rows.Reverse();
        AskAnswer = string.Join('\n', rows);
    }

    private void StopAsk()
    {
        _askEnds?.Cancel();
        _askEnds?.Dispose();
        _askEnds = null;
    }
}
