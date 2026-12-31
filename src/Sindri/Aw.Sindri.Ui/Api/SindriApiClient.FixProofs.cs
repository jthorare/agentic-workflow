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
}
