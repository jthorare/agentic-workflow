using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>
/// Reads the proof entries for one pull request from
/// <c language="text">$AW_SINDRI_HOME/reviews/proofs/&lt;repoId&gt;/&lt;number&gt;.json</c>. A missing, unreadable or invalid file
/// returns <see cref="SindriErrors.ReadyProofUnavailable"/> (SND-READY-002), so readiness holds.
/// </summary>
internal sealed class FileProjectProofSource(ISindriHome home) : IProjectProofSource
{
    private readonly string _root = Path.Combine(home.Path, "reviews", "proofs");

    public async ValueTask<Result<IReadOnlyList<ProofEntry>>> Read(ProjectProofRequest request, CancellationToken cancellationToken)
    {
        var parsed = await ReadinessJsonFile.Read<ProofEntry[]>(_root, request, "no project proof for this pull request", cancellationToken).ConfigureAwait(false);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        return parsed.Value.Any(static e => e is null || string.IsNullOrWhiteSpace(e.Requirement) || !Enum.IsDefined(e.Origin) || e.ArtifactDigests.Any(static d => string.IsNullOrWhiteSpace(d)))
            ? SindriErrors.ReadyProofUnavailable.With("the project proof file contains an invalid entry")
            : Results.Success<IReadOnlyList<ProofEntry>>(parsed.Value);
    }
}
