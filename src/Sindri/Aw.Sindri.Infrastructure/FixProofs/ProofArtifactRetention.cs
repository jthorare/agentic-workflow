using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>
/// Deletes old screenshots under 'proofs/staging' and 'proofs/cards' in Sindri's folder, and under '&lt;repo&gt;/verification' in the toolkit's state folder.
/// Agents can write the last one, so a link in it could point anywhere: the walk enters no linked folder and deletes no linked file.
/// </summary>
/// <param name="home">Sindri's folder.</param>
/// <param name="stateDirectory">The toolkit's state folder.</param>
/// <param name="logger">Says which links were skipped.</param>
internal sealed partial class ProofArtifactRetention(ISindriHome home, string stateDirectory, ILogger<ProofArtifactRetention> logger) : IProofImages
{
    private const string Packs = "verification";

    public ValueTask<Result<int>> DeleteBefore(DateTimeOffset before, CancellationToken cancellationToken)
    {
        try
        {
            var deleted = 0;
            foreach (var root in Roots())
            {
                deleted += Walk(root, before, cancellationToken);
            }

            return ValueTask.FromResult<Result<int>>(deleted);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ValueTask.FromResult<Result<int>>(SindriErrors.ProofStoreUnusable.With(e.Message));
        }
    }

    private IEnumerable<DirectoryInfo> Roots()
    {
        // why the folder between too: a linked 'proofs' would lead both roots away
        var proofs = new DirectoryInfo(Path.Combine(home.Path, "proofs"));
        if (Usable(proofs))
        {
            yield return new DirectoryInfo(FileProofPacks.Root(home));
            yield return new DirectoryInfo(Path.Combine(proofs.FullName, "cards"));
        }

        var state = new DirectoryInfo(stateDirectory);
        foreach (var repo in state.Exists ? state.EnumerateDirectories() : [])
        {
            if (!IsLink(repo))
            {
                yield return new DirectoryInfo(Path.Combine(repo.FullName, Packs));
            }
        }
    }

    private int Walk(DirectoryInfo root, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var deleted = 0;
        var open = new Stack<DirectoryInfo>([root]);
        while (open.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Usable(folder))
            {
                continue;
            }

            foreach (var entry in folder.EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo inner)
                {
                    open.Push(inner);
                }
                else if (Expired(entry, before)
                    && CanonicalProofPath.Find(root.FullName, Path.GetRelativePath(root.FullName, entry.FullName)
                        .Replace(Path.DirectorySeparatorChar, '/')) is { IsSuccess: true } found)
                {
                    File.Delete(found.Value);
                    deleted++;
                }
            }
        }

        return deleted;
    }

    private bool Expired(FileSystemInfo entry, DateTimeOffset before)
    {
        if (!string.Equals(entry.Extension, ".png", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (IsLink(entry))
        {
            LinkSkipped(logger, entry.Name);
            return false;
        }

        return entry.LastWriteTimeUtc < before.UtcDateTime;
    }

    private bool Usable(DirectoryInfo folder)
    {
        if (!folder.Exists)
        {
            return false;
        }

        if (!IsLink(folder))
        {
            return true;
        }

        LinkSkipped(logger, folder.Name);
        return false;
    }

    private static bool IsLink(FileSystemInfo entry) => entry.Attributes.HasFlag(FileAttributes.ReparsePoint);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The screenshot cleanup skipped the link {Name}")]
    private static partial void LinkSkipped(ILogger logger, string name);
}
