using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Reads the proof of the open card (<see cref="BoardHubViewModel"/>, continued; issue 7049).</summary>
internal sealed partial class BoardHubViewModel
{
    // the pictures of one proof never change, so a board that reads itself again doesn't fetch them again
    private (string Card, DateTimeOffset At, ReadOnlyMemory<byte>? Before, ReadOnlyMemory<byte>? After) _proofPictures = (string.Empty, default, null, null);
    private int _proofReads;

    /// <summary>Reads the open card's proof and, once per proof, its pictures.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that ends when the card shows them.</returns>
    internal async Task LoadProof(CancellationToken cancellationToken)
    {
        if (ProvenCard is not { } card || _url is not { } api)
        {
            return;
        }

        var asked = ++_proofReads;
        SayReading(card);
        var read = await _api.GetCardProof(api, card.Id, cancellationToken).ConfigureAwait(true);
        if (asked != _proofReads)
        {
            return;
        }

        if (read.IsError)
        {
            card.Proof = BoardCardProof.Unread(Labels.ProofUnread(read.Error));
            return;
        }

        var shown = BoardCardProof.Of(read.Value);
        if (read.Value.Proof is not { } proof)
        {
            card.Proof = shown;
            return;
        }

        if (!HasPicturesOf(card.Id, proof))
        {
            card.Proof = shown;
            var (before, after) = await PicturesOf(api, card.Id, proof, cancellationToken).ConfigureAwait(true);
            if (asked != _proofReads)
            {
                return;
            }

            _proofPictures = (card.Id, proof.At, before, after);
        }

        card.Proof = shown with { Before = _proofPictures.Before, After = _proofPictures.After };
    }

    private BoardCardViewModel? ProvenCard => IsStoredCard || SelectedCard is { IsReadOnly: true } ? SelectedCard : null;

    // only a card that is known to have a proof says so, or every card would flash the line
    private void SayReading(BoardCardViewModel card)
    {
        if (_outcomes?.GetValueOrDefault(card.Id) is { Verdict: not null } && !card.Proof.HasVerdict)
        {
            card.Proof = BoardCardProof.Reading;
        }
    }

    private bool HasPicturesOf(string card, FixProofView proof) =>
        string.Equals(_proofPictures.Card, card, StringComparison.Ordinal) && _proofPictures.At == proof.At;

    private async Task<(ReadOnlyMemory<byte>? Before, ReadOnlyMemory<byte>? After)> PicturesOf(
        Uri api, string card, FixProofView proof, CancellationToken cancellationToken) =>
        (await Picture(api, card, proof, "old", cancellationToken).ConfigureAwait(true),
            await Picture(api, card, proof, "new", cancellationToken).ConfigureAwait(true));

    private async Task<ReadOnlyMemory<byte>?> Picture(Uri api, string card, FixProofView proof, string side, CancellationToken cancellationToken)
    {
        if (!proof.Pictures.Contains(side, StringComparer.Ordinal))
        {
            return null;
        }

        var read = await _api.GetProofPicture(api, card, side, cancellationToken).ConfigureAwait(true);
        var bytes = new byte[read.IsError ? 0 : read.Value.Png.Length];
        return bytes.Length > 0 && Convert.TryFromBase64String(read.Value.Png, bytes, out var written) ? bytes.AsMemory(0, written) : default(ReadOnlyMemory<byte>?);   // why default: a bare null turns into an empty picture
    }
}
