using Aw.Evidence.Core;
using Aw.Evidence.Core.Files;
using Aw.Evidence.Core.Ids;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Evidence.Features.IosRun;

internal sealed class IosRunValidator : IValidator<IosRunRequest>
{
    public Result<Unit> Validate(IosRunRequest value)
    {
        if (!value.ManifestPath.StartsWith('/') || !value.RunDirectory.StartsWith('/') || !value.Repo.StartsWith('/'))
        {
            return EvidenceErrors.Invalid.With("manifest, run directory and repo paths must be absolute");
        }

        if (!RunId.TryFrom(RunPath.NameOf(value.RunDirectory), out _))
        {
            return EvidenceErrors.Invalid.With("the run directory needs a name (it is the run id)");
        }

        if (value.Poses.Count == 0)
        {
            return EvidenceErrors.Invalid.With("name at least one pose");
        }

        if (value.Looks.Count == 0)
        {
            return EvidenceErrors.Invalid.With("name at least one look");
        }

        return value.LockTimeout < TimeSpan.Zero ? EvidenceErrors.Invalid.With("the lock timeout must not be negative") : Unit.Value;
    }
}
