using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Missions;

/// <summary>A switch names one stage or one wave. A request with neither is refused, so a misspelt field never switches every stage.</summary>
internal sealed class SetMissionMergeValidator : IValidator<SetMissionMergeRequest>
{
    public Result<Unit> Validate(SetMissionMergeRequest value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value is { Stage.Length: > 0, Wave: null } or { Stage: null, Wave: >= 1 }
            ? Unit.Value
            : SindriErrors.InvalidInput.With("name one stage or one wave, not both (fix: --stage <stage> or --wave <n>, from 1)");
    }
}
