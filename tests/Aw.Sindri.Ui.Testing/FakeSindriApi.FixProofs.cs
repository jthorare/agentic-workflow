using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The proof of a card's repair (issue 7049).</summary>
internal sealed partial class FakeSindriApi
{
    /// <summary>What GetCardProof answers for every card: no check until a test sets one.</summary>
    public Result<CardProofView> CardProof { get; set; } = new CardProofView();

    /// <summary>The picture of each side, in base64.</summary>
    public Dictionary<string, string> ProofPictures { get; } = new(StringComparer.Ordinal);

    /// <summary>How many pictures were asked for.</summary>
    public int ProofPictureCalls { get; private set; }

    public Task<Result<CardProofView>> GetCardProof(Uri api, string card, CancellationToken cancellationToken) => Held("proof", CardProof);

    public Task<Result<ProofPictureView>> GetProofPicture(Uri api, string card, string side, CancellationToken cancellationToken)
    {
        ProofPictureCalls++;
        return Held<ProofPictureView>("proof picture", new ProofPictureView(ProofPictures.GetValueOrDefault(side, string.Empty)));
    }

    /// <summary>What GetBoardOutcomes answers for each board: an empty list until a test sets one.</summary>
    public Dictionary<string, Result<BoardOutcomesView>> BoardOutcomes { get; } = new(StringComparer.Ordinal);

    /// <summary>What GetStoredCard answers; not found until a test sets one.</summary>
    public Dictionary<string, BoardCardRowView> StoredCards { get; } = new(StringComparer.Ordinal);

    public Task<Result<BoardOutcomesView>> GetBoardOutcomes(Uri api, string board, CancellationToken cancellationToken) =>
        Held("outcomes " + board, BoardOutcomes.GetValueOrDefault(board) ?? new BoardOutcomesView(board));

    public Task<Result<StoredCardView>> GetStoredCard(Uri api, string card, CancellationToken cancellationToken) =>
        Held<StoredCardView>("stored " + card, StoredCards.TryGetValue(card, out var row) ? new StoredCardView(row) : new Error("SND-CARD-404", ErrorKind.NotFound, "No such card"));
}
