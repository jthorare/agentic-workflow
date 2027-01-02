using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Api;

/// <summary>The proof of a repair (issue 7049).</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<CardProofView>> GetCardProof(Uri api, string card, CancellationToken cancellationToken) =>
        Call<CardProofView>(api, HttpMethod.Get, BoardRoutes.Proof(card), cancellationToken);

    /// <inheritdoc />
    public Task<Result<ProofPictureView>> GetProofPicture(Uri api, string card, string side, CancellationToken cancellationToken) =>
        Call<ProofPictureView>(api, HttpMethod.Get, BoardRoutes.Proof(card) + "/" + side, cancellationToken);

    /// <inheritdoc />
    public Task<Result<BoardOutcomesView>> GetBoardOutcomes(Uri api, string board, CancellationToken cancellationToken) =>
        Get<BoardOutcomesView>(api, BoardRoutes.Outcomes(board), cancellationToken, view: true);

    /// <inheritdoc />
    public Task<Result<StoredCardView>> GetStoredCard(Uri api, string card, CancellationToken cancellationToken) =>
        Get<StoredCardView>(api, BoardRoutes.CardDetail(card), cancellationToken, view: true);
}
