namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): a failed start or a file that isn't valid goes to the card's agent. A changed step needs a new approval.</summary>
internal sealed partial class TryItViewModel
{
    private bool _isFileBad;
    private bool _isFixAsked;

    /// <summary>True when the card's agent can be asked to repair the workshop file.</summary>
    public bool CanAskFix => !_isFixAsked && (Stage == TryStage.Failed || (Stage == TryStage.Error && _isFileBad));

    /// <summary>Tells the card's agent why the app didn't start.</summary>
    internal async Task AskFix()
    {
        if (!CanAskFix || IsBusy || _target is not { } target || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        var again = Stage == TryStage.Failed ? Labels.TryStartAgain : Labels.WorkshopTryAgain;
        Busy(busy: true);
        SetNote(string.Empty);
        var woke = await Wake(address, target.Card, RecipeAsk.Fix(Text, Lines), token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        _isFixAsked = !woke.IsError;
        SetNote(woke.IsError ? Labels.RecipeFixNotAsked(woke.Error) : Labels.RecipeFixAsked(woke.Value.Outcome, again));
        ShowAll();
    }
}
