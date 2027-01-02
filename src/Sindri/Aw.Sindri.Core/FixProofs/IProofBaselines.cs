using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Port: the pictures a person accepted, one for each screen of a repository. SND-PROOF-005 when they can't be read or written.</summary>
public interface IProofBaselines
{
    /// <summary>Makes a picture the one that the screen is compared with.</summary>
    /// <param name="repo">The repository, as 'owner/name'.</param>
    /// <param name="key">The screen's name.</param>
    /// <param name="png">The picture.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The SHA-256 of the picture it replaced, or null when there was none.</returns>
    public ValueTask<Result<string?>> Accept(string repo, string key, ReadOnlyMemory<byte> png, CancellationToken cancellationToken);

    /// <summary>Copies every accepted picture of a repository into a folder, as '&lt;key&gt;.png' that can only be read.</summary>
    /// <param name="repo">The repository.</param>
    /// <param name="folder">The folder; it is made.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>How many were copied.</returns>
    public ValueTask<Result<int>> SnapshotForRepo(string repo, string folder, CancellationToken cancellationToken);
}
