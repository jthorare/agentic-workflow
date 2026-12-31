using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.Api;

internal partial interface ISindriApi
{
    /// <summary>GET /sindri/board-cards/{card}/proof: the card's check and its newest proof.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The proof, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<CardProofView>> GetCardProof(Uri api, string card, CancellationToken cancellationToken);

    /// <summary>GET /sindri/board-cards/{card}/proof/{side}: a picture of the newest proof.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card.</param>
    /// <param name="side">'old' or 'new'.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The picture, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<ProofPictureView>> GetProofPicture(Uri api, string card, string side, CancellationToken cancellationToken);
}
