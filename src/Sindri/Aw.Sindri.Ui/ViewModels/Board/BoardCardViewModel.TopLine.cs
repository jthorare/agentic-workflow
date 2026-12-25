namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the board's top line reads of a card (<see cref="BoardCardViewModel"/>, continued; issue 6076).</summary>
internal sealed partial class BoardCardViewModel
{
    /// <summary>True when its run or its live session asked something.</summary>
    internal bool AsksSomething =>
        HasWaitingQuestion || IsSessionAsking || (IsSessionOnly && string.Equals(SessionState, "asking", StringComparison.OrdinalIgnoreCase));

    /// <summary>When it began to wait, as the server says it; null when nothing says so.</summary>
    internal DateTimeOffset? WaitingSince => _status?.Since;

    /// <summary>What the top line says after the title of a card that waits.</summary>
    internal string TopLineReason =>
        HasWaitingQuestion ? Labels.BoardTopAsks(WaitingQuestion)
        : AsksSomething ? Labels.BoardTopAsksForYou
        : !IsWaiting && !IsFailed && !IsPrBroken ? Labels.BoardTopLeftBehind
        : " · " + (_status is { } served ? BoardText.Clean(served.Line) : StatusWord);
}
