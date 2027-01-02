using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.FixProofs;

// Real files in a folder of its own. No fake of the port exists, so this is the only adapter that runs the contract.
[Lane(TestLane.Integration)]
public sealed class ProofArtifactRetentionContractTests : ProofImagesContract, IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    internal override IProofImages Create(params IReadOnlyList<DateTimeOffset> written)
    {
        var shots = Directory.CreateDirectory(Path.Combine(_home.Path, "proofs", "staging", "run-1")).FullName;
        for (var i = 0; i < written.Count; i++)
        {
            var shot = Path.Combine(shots, i.ToString(CultureInfo.InvariantCulture) + ".png");
            File.WriteAllText(shot, "x");
            File.SetLastWriteTimeUtc(shot, written[i].UtcDateTime);
        }

        return new ProofArtifactRetention(new FakeSindriHome(_home.Path), Path.Combine(_home.Path, "state"), NullLogger<ProofArtifactRetention>.Instance);
    }
}
