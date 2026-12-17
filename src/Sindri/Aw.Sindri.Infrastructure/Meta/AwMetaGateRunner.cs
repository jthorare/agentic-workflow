using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Meta;

/// <summary>The aw-meta gate bridge of 'meta_gate_run' (D12). Red: not built yet.</summary>
/// <param name="runner">Runs aw-meta.</param>
/// <param name="profiles">The live profile: the repo's directory.</param>
/// <param name="environment">Reads AW_SINDRI_AW_META.</param>
internal sealed class AwMetaGateRunner(IToolRunner runner, IApprovedProfile profiles, Func<string, string?> environment) : IMetaGatePort
{
    public ValueTask<Result<MetaGateVerdict>> Run(MetaGateAsk ask, CancellationToken cancellationToken)
    {
        _ = (runner, profiles, environment);
        throw new NotSupportedException("red: the aw-meta gate bridge is not built yet");
    }
}
