using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <content>Reads the texts and saves them. A text that changed on the computer meanwhile is shown, never overwritten unseen.</content>
internal sealed partial class StandingInstructionsViewModel
{
    private const string Changed = "SND-INST-409";

    private async Task Read()
    {
        var board = _board?.Id;
        IsLoading = !TextOf(board).IsRead;
        Problem = null;
        var boards = _ports.Boards(CancellationToken.None);
        var error = await ReadText(board).ConfigureAwait(true);
        if (await boards.ConfigureAwait(true) is { IsError: false } listed)
        {
            _boards = listed.Value.Boards ?? [];
            DrawScopes();
        }

        IsLoading = false;

        // why: another scope may have been picked meanwhile, and this error isn't about it
        if (error is { } failed && IsShown(board))
        {
            Problem = _ports.Mismatch(failed, "standing instructions") ?? $"Couldn't read the instructions: {UntrustedText.Line(failed.Message)}";
        }

        Retell();
    }

    private async Task<Error?> ReadText(string? board)
    {
        var read = await _ports.ReadInstructions(board, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            return read.Error;
        }

        var view = read.Value;
        var text = TextOf(board);

        // why: a save under typed text names the version that was on screen when typing began, so that a newer one is never overwritten unseen
        if (!text.IsDirty)
        {
            text.Take(board is null ? view.All : view.Board, board is null ? view.AllSha256 : view.BoardSha256);
        }

        return null;
    }

    private async Task Write(string words)
    {
        // why: what the owner confirms is what is sent
        var (board, scope, text) = (_board?.Id, Scope, Text);
        var summary = words.Length == 0 ? $"Clear the instructions for {scope}" : $"Save the instructions for {scope}";
        (Status, Problem) = (null, null);
        IsSaving = true;
        try
        {
            var target = new WriteTarget(board ?? "all agents", text.Sha256?[..Math.Min(8, text.Sha256.Length)], summary);
            if (await _ports.Gate.Confirm(target, CancellationToken.None).ConfigureAwait(true) is null)
            {
                Status = "Not confirmed. Nothing was saved.";
                return;
            }

            var saved = await _ports.SaveInstructions(new SetStandingInstructionsBody(words, board, text.Sha256), CancellationToken.None).ConfigureAwait(true);
            if (saved.IsError)
            {
                await Refused(saved.Error, board, words).ConfigureAwait(true);
                return;
            }

            Saved(text, words);
        }
        finally
        {
            IsSaving = false;
            IsClearing = false;
        }
    }

    private void Saved(InstructionsText text, string words)
    {
        text.Draft = words;
        text.Take(words, text.Sha256 is null ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(words))));
        Theirs = null;
        Status = words.Length == 0 ? "Cleared." : "Saved. Agents that start from now on get it.";
    }

    private async Task Refused(Error error, string? board, string words)
    {
        if (!string.Equals(error.Code, Changed, StringComparison.Ordinal))
        {
            Problem = _ports.Mismatch(error, "standing instructions")
                ?? (string.Equals(error.Code, SindriUiErrors.Unreachable.Code, StringComparison.Ordinal)
                    ? $"No answer from {_ports.Computer}. Your text is kept here. Try again."
                    : "Couldn't save: " + UntrustedText.Line(error.Message));
            return;
        }

        var read = await _ports.ReadInstructions(board, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            Problem = $"The instructions changed on {_ports.Computer}, and the newer text couldn't be read. Your text is kept here. Try again.";
            return;
        }

        var (theirs, sha) = board is null ? (read.Value.All, read.Value.AllSha256) : (read.Value.Board, read.Value.BoardSha256);
        var text = TextOf(board);
        text.Take(theirs, sha);
        if (string.Equals(theirs, words, StringComparison.Ordinal))
        {
            Saved(text, words); // why: the answer to an earlier save was lost, and it had worked
            return;
        }

        if (words.Length == 0)
        {
            text.Discard();
            Problem = $"These instructions changed on {_ports.Computer} since you read them, so nothing was cleared. This is the newer text.";
            return;
        }

        Theirs = theirs;
        Problem = $"These instructions changed on {_ports.Computer} since you read them. Your text is kept. Save again to replace the newer text.";
    }

    private void TakeTheirs()
    {
        Text.Discard();
        (Theirs, Problem) = (null, null);
        Retell();
    }

    private bool IsShown(string? board) => string.Equals(board, _board?.Id, StringComparison.Ordinal);
}
