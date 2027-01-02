using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Port: the screenshots of proofs and verification packs on disk.</summary>
public interface IProofImages
{
    /// <summary>Deletes the PNG files that were last written before a time. Texts, packs and signatures stay, and no link is followed.</summary>
    /// <param name="before">The time.</param>
    /// <param name="cancellationToken">Cancels the walk.</param>
    /// <returns>How many it deleted.</returns>
    public ValueTask<Result<int>> DeleteBefore(DateTimeOffset before, CancellationToken cancellationToken);
}
