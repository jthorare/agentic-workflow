namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The step a card's failed run stopped at, read from the run error as the engine wrote it: "node 'build' failed: lost: ..." or "node 'build' failed on item 2: ...".</summary>
/// <param name="Node">The step's id, or empty when neither the error nor the card names one.</param>
/// <param name="InLoop">True when the step ran once per item of a for_each.</param>
/// <param name="CanContinue">True when the session was lost or interrupted, so the step may be finished on its saved branch.</param>
internal sealed record BoardFailedStep(string Node, bool InLoop, bool CanContinue)
{
    private const string Head = "node '";

    /// <summary>Reads the step.</summary>
    /// <param name="error">The run's error, or null.</param>
    /// <param name="stoppedAt">The step the card says the run stopped at, for an error that names none.</param>
    /// <returns>The step.</returns>
    public static BoardFailedStep Of(string? error, string? stoppedAt)
    {
        var text = BoardText.Clean(error);
        var close = text.StartsWith(Head, StringComparison.Ordinal) ? text.IndexOf('\'', Head.Length) : -1;
        if (close < 0)
        {
            return new(BoardText.Clean(stoppedAt), InLoop: false, CanContinue: false);
        }

        // why: the engine continues only a step whose own error starts with one of these two words
        var rest = text[(close + 1)..];
        return new(
            text[Head.Length..close],
            rest.StartsWith(" failed on item ", StringComparison.Ordinal),
            rest.StartsWith(" failed: lost:", StringComparison.Ordinal) || rest.StartsWith(" failed: interrupted:", StringComparison.Ordinal));
    }
}
