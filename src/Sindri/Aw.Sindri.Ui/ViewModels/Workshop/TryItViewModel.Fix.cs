namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>"Try it" (continued): a failed start or a file that isn't valid goes to the card's agent. A changed step needs a new approval.</summary>
internal sealed partial class TryItViewModel
{
    private bool _isFileBad;
    private bool _isFixAsked;

    /// <summary>The exact text the agent would get, while the person reads it; else empty.</summary>
    public string FixDraft { get; private set; } = string.Empty;

    public bool HasFixDraft => FixDraft.Length > 0;

    /// <summary>True when the card's agent can be asked to repair the workshop file.</summary>
    public bool CanAskFix => !_isFixAsked && !HasFixDraft && (Stage == TryStage.Failed || (Stage == TryStage.Error && _isFileBad));

    /// <summary>Shows what the card's agent would be told. Nothing is sent.</summary>
    internal void AskFix()
    {
        if (CanAskFix && !IsBusy)
        {
            SetNote(string.Empty);
            FixDraft = RecipeAsk.Fix(Text, Lines);
            ShowAll();
        }
    }

    /// <summary>Takes the text back.</summary>
    internal void CancelFix()
    {
        if (HasFixDraft && !IsBusy)
        {
            FixDraft = string.Empty;
            SetNote(string.Empty);
            ShowAll();
        }
    }

    /// <summary>Sends the text the person read to the card's agent.</summary>
    internal async Task SendFix()
    {
        if (!HasFixDraft || IsBusy || _target is not { } target || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        var again = Stage == TryStage.Failed ? Labels.TryStartAgain : Labels.WorkshopTryAgain;
        Busy(busy: true);
        SetNote(string.Empty);
        var woke = await Wake(address, target.Card, FixDraft, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (woke.IsError)
        {
            SetNote(Labels.RecipeFixNotSent(woke.Error));
            return;
        }

        (_isFixAsked, FixDraft) = (true, string.Empty);
        SetNote(Labels.RecipeFixAsked(woke.Value.Outcome, again));
        ShowAll();
    }
}
