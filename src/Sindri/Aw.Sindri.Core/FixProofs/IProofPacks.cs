using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Keeps the packs Sindri itself vouches for. A pack that was not kept through this port can't become a proof.</summary>
public interface IProofPacks
{
    /// <summary>Writes a pack to the owner-only folder and signs it with a key that lives in this process only.</summary>
    /// <param name="card">The card.</param>
    /// <param name="head">The commit.</param>
    /// <param name="run">The run's name: letters, digits, '-' and '_'.</param>
    /// <param name="pack">The pack's bytes.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The pack's digest ('sha256:…'), or the error of the write.</returns>
    public ValueTask<Result<string>> Stage(BoardCardId card, string head, string run, ReadOnlyMemory<byte> pack, CancellationToken cancellationToken);
}
