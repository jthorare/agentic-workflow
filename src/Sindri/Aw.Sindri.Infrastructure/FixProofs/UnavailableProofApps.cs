using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>Stands where the runner of issue 7047 goes: until that is registered, a proof ends with SND-PROOF-003 and writes nothing.</summary>
internal sealed class UnavailableProofApps : IProofApps
{
    public ValueTask<Result<IProofApp>> Start(string repoPath, string commit, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<IProofApp>>(SindriErrors.ProofAppsMissing.With("Sindri can't start this repo's app yet (issue 7047 adds that)"));
}
