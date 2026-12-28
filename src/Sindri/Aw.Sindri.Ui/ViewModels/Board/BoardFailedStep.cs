namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The step a card's failed run stopped at, read from the run error as the engine wrote it: "node 'build' failed: lost: ..." or "node 'build' failed on item 2: ...".</summary>
/// <param name="Node">The step's id, or empty when neither the error nor the card names one.</param>
/// <param name="IsCode">True when a code step's own code failed: it reads what the steps before it saved, so the same input fails again.</param>
/// <param name="CanContinue">True when the session was lost, interrupted or stopped, so the step may be finished on its saved branch.</param>
internal sealed record BoardFailedStep(string Node, bool IsCode, bool CanContinue)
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
            return new(BoardText.Clean(stoppedAt), IsCode: false, CanContinue: false);
        }

        // why: the engine continues only a step whose own error starts with one of these words
        var rest = text[(close + 1)..];
        return new(
            text[Head.Length..close],
            rest.Split(": ", 2)[^1].StartsWith("SND-CODE-", StringComparison.Ordinal),   // the failure after " failed: " or " failed on item 2: "
            rest.StartsWith(" failed: lost:", StringComparison.Ordinal) || rest.StartsWith(" failed: interrupted:", StringComparison.Ordinal) || rest.StartsWith(" failed: stopped:", StringComparison.Ordinal));
    }
}
