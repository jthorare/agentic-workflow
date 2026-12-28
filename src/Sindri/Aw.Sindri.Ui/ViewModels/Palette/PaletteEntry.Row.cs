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
    public string Detail { get; private init; } = string.Empty;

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

    private PaletteDot Dot { get; init; }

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
