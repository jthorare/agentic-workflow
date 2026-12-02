namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>
/// The pause after the last keystroke at the concept layer (#2976): each keystroke cancels the previous wait and starts a new one.
/// A holder, not a token field on the page, so the page's other calls aren't asked to pass the typing token (MA0040).
/// </summary>
internal sealed class TypingPause : IDisposable
{
    private CancellationTokenSource? _pause;

    /// <summary>Cancels the previous wait and returns the token of a new one.</summary>
    public CancellationToken Next()
    {
        Cancel();
        _pause = new CancellationTokenSource();
        return _pause.Token;
    }

    /// <summary>Cancels the current wait, if any.</summary>
    public void Cancel()
    {
        var pause = _pause;
        _pause = null;
        if (pause is not null)
        {
            pause.Cancel();
            pause.Dispose();
        }
    }

    /// <summary>Cancels and frees the current wait.</summary>
    public void Dispose() => Cancel();
}
