using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// The text a person changed (<see cref="FaultMarkViewModel"/>, continued; issue 7120): it stays, with the part and the picture it is about, until the person sends it or takes the change back.
/// </summary>
internal sealed partial class FaultMarkViewModel
{
    private string _made = string.Empty;
    private (MarkedPart Part, PagePicture? Picture, bool Sends, string Details, string Made)? _draft;

    /// <summary>True when the text is no longer the one made of the marked part.</summary>
    public bool IsTextChanged => HasPart && !string.Equals(Details, _made, StringComparison.Ordinal);

    /// <summary>Takes the person's changes of the text back.</summary>
    internal void UndoText() => (Details, Problem) = (_made, string.Empty);

    // A click on another part would replace the person's words, so it only says how to go on.
    private bool KeepsText()
    {
        if (IsTextChanged)
        {
            Problem = Labels.FaultTextKept;
        }

        return IsTextChanged;
    }

    private bool TakesMark() => IsMarking && !IsSending && !KeepsText();

    private void KeepDraft() => _draft = IsTextChanged && Part is { } part ? (part, Picture, SendsPicture, Details, _made) : null;

    // Without an outline: the page may be another one by now.
    private void TakeDraft()
    {
        if (_draft is not { } draft)
        {
            return;
        }

        _draft = null;
        _made = draft.Made;
        (Part, Picture, Details) = (draft.Part, draft.Picture, draft.Details);
        SendsPicture = draft.Sends;
    }
}
