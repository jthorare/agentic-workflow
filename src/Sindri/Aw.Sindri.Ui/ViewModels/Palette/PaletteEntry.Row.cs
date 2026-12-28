using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Palette;

/// <summary>How a work row is drawn (<see cref="PaletteEntry"/>, continued; issue 6088): a state dot, the title and its key, and the board or repository and the state under it.</summary>
internal sealed partial class PaletteEntry
{
    private const string Between = " · ";

    /// <summary>The row's first line: the title without its key; a command's label.</summary>
    public string Title { get => field ?? Label; private init; }

    /// <summary>A work row's number, key or agent, at its right; empty otherwise.</summary>
    public string Tag { get; private init; } = string.Empty;

    /// <summary>True when it shows one.</summary>
    public bool HasTag => Tag.Length > 0;

    /// <summary>The second line: where it is and its state in words; empty for a command.</summary>
    public string Detail { get; private set; } = string.Empty;

    /// <summary>True when it has a second line.</summary>
    public bool HasDetail => Detail.Length > 0;

    /// <summary>True for a card, agent, pull request or issue.</summary>
    public bool HasDot => HeldBy is not null;

    /// <summary>The dot is that of something at work.</summary>
    public bool IsDotRunning => Dot == PaletteDot.Running;

    /// <summary>The dot is that of something that waits.</summary>
    public bool IsDotWaiting => Dot == PaletteDot.Waiting;

    /// <summary>The dot is that of something that failed.</summary>
    public bool IsDotFailed => Dot == PaletteDot.Failed;

    /// <summary>For a work row, whether a board card holds it (Ctrl+Enter shows that card); null for a command.</summary>
    internal Func<BoardCardViewModel, bool>? HeldBy { get; private init; }

    private PaletteDot Dot { get; set; }

    // a pull request's repository, kept for when its tests are said in place of "open"
    private string Place { get; init; } = string.Empty;

    /// <summary>Where the typed letters start in <see cref="Title"/>.</summary>
    public int MatchStart { get; private set; }

    /// <summary>How many of them are bold; 0 for none.</summary>
    public int MatchLength { get; private set; }

    /// <summary>Gives an agent's row the board of the card that holds its session, and the step of the card's run while it is at work.</summary>
    /// <param name="board">The board's name, or null.</param>
    /// <param name="card">The card.</param>
    /// <param name="state">The session's state as served.</param>
    /// <param name="current">True while the board read is kept current: only then is the step said.</param>
    internal void OnCard(string? board, BoardCardViewModel card, string state, bool current) =>
        Detail = Line(board, string.Equals(state, "running", StringComparison.Ordinal) && current && card.StepWords is { } step ? step : BoardText.Clean(SessionChips.Word(state)));

    /// <summary>Marks the typed letters in a work row's title. A command matches letter by letter, so none of it is marked.</summary>
    /// <param name="query">The query, lower case, without spaces.</param>
    internal void Mark(string query) => (MatchStart, MatchLength) = HasDot ? PaletteMatch.In(Title, query) : (0, 0);

    /// <summary>A pull request a card holds says how its tests went; the search itself knows only that it is open.</summary>
    /// <param name="cards">The cards the board holds.</param>
    internal void ShowChecks(IEnumerable<BoardCardViewModel> cards)
    {
        // several cards may hold it: a failure on any of them is said first, then a run
        var checks = cards.Where(card => HeldBy?.Invoke(card) == true).Select(static card => card.Checks).ToHashSet(StringComparer.Ordinal);
        var (words, dot) =
            checks.Contains("fail") ? (Labels.PaletteTestsFailed, PaletteDot.Failed)
            : checks.Contains("running") ? (Labels.PaletteTestsRunning, PaletteDot.Running)
            : checks.Contains("pass") ? (Labels.PaletteTestsPassed, PaletteDot.Quiet)
            : (string.Empty, PaletteDot.Quiet);
        if (words.Length > 0)
        {
            (Detail, Dot) = (Line(Place, words), dot);
        }
    }

    // what a screen reader says: the label (it holds a number or key), an agent's program, then the second line
    private string WorkName => string.Join(
        ", ",
        new[] { Label, Label.Contains(Tag, StringComparison.Ordinal) ? string.Empty : Tag, Detail.Replace(Between, ", ", StringComparison.Ordinal) }.Where(static part => part.Length > 0));

    private static string Line(string? where, string state) => string.IsNullOrWhiteSpace(where) ? state : where + Between + state;

    private static (PaletteDot Dot, string Word) StateOf(BoardCardViewModel card) =>
        card.IsStarting ? (PaletteDot.Running, Labels.BoardStartingAgent)   // first, as the card's own line does
        : card.IsFailed ? (PaletteDot.Failed, Labels.PaletteStateFailed)
        : card.IsWaiting ? (PaletteDot.Waiting, Labels.PaletteStateWaiting)
        : card.IsActive ? (PaletteDot.Running, Labels.PaletteStateRunning)
        : (PaletteDot.Quiet, BoardText.Clean(card.Column));
}
