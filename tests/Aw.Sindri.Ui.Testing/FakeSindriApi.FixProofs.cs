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
}
