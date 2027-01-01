using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>
/// "Try it" (continued): Sindri drafts the workshop file from the repo's own files, and saves it after the person's yes (issue 6114, parity
/// row 119). Saving approves nothing and starts nothing.
/// Ported from Clawban, blood/learn/discover.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
internal sealed partial class TryItViewModel
{
    private const string NothingToDraftFromCode = "SND-WORKSHOP-009";
    private const string FileThereCode = "SND-WORKSHOP-010";

    private string _draft = string.Empty;

    /// <summary>True when Sindri can be asked for a draft.</summary>
    public bool CanDraft => Stage == TryStage.NoFile;

    public bool CanSaveDraft => Stage == TryStage.Draft;

    /// <summary>Reads the repo's files and shows the drafted steps; nothing is written.</summary>
    internal async Task DraftFile()
    {
        if (!CanDraft || IsBusy || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        SetNote(string.Empty);
        await ShowDraft(address, token).ConfigureAwait(true);
    }

    /// <summary>Writes the draft the person read, then asks for the approval of its steps.</summary>
    internal async Task SaveDraft()
    {
        if (!CanSaveDraft || IsBusy || url() is not { } address)
        {
            return;
        }

        var token = _asked.Token;
        Busy(busy: true);
        var answer = await api.WriteWorkshopDraft(address, new WriteWorkshopDraftBody(_draft, Repo: null, _worktree), token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        // a file that appeared meanwhile is read like a saved one: its steps still need the person's yes
        if (!answer.IsError || Is(answer.Error, FileThereCode))
        {
            await Saved(address, answer.IsError ? answer.Error.Message : Labels.DraftSaved, token).ConfigureAwait(true);
        }
        else if (Is(answer.Error, ChangedCode))
        {
            await ShowDraft(address, token).ConfigureAwait(true);
            NoteIfCurrent(Labels.DraftChanged, token);
        }
        else
        {
            Busy(busy: false);
            SetNote(answer.Error.Message);
        }
    }

    private async Task Saved(Uri address, string note, CancellationToken token)
    {
        Busy(busy: false);
        await Look(address, start: false, token).ConfigureAwait(true);
        NoteIfCurrent(note, token);
    }

    private void NoteIfCurrent(string note, CancellationToken token)
    {
        if (!token.IsCancellationRequested)
        {
            SetNote(note);
        }
    }

    /// <summary>Drops the draft that shows.</summary>
    internal void DropDraft()
    {
        if (CanSaveDraft && !IsBusy)
        {
            ShowNoFile();
        }
    }

    private async Task ShowDraft(Uri address, CancellationToken token)
    {
        var answer = await api.GetWorkshopDraft(address, _worktree, token).ConfigureAwait(true);
        if (token.IsCancellationRequested)
        {
            return;
        }

        Busy(busy: false);
        if (answer.IsError)
        {
            SetNote(Is(answer.Error, NothingToDraftFromCode) ? Labels.DraftNothing : answer.Error.Message);
        }
        else if (answer.Value.Exists)
        {
            await Look(address, start: false, token).ConfigureAwait(true);
        }
        else
        {
            var draft = answer.Value;
            _draft = draft.Hash;
            var body = new TryBody(TrySteps.Rows(draft.Steps, []), draft.Notes, string.Empty);
            Show(TryStage.Draft, Labels.DraftTitle, Labels.DraftFrom(string.Join(", ", draft.From)), body);
        }
    }
}
