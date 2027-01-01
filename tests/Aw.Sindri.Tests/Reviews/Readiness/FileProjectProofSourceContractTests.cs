using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Infrastructure.Reviews.Readiness;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Readiness;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews.Readiness;

[Lane(TestLane.Integration)]
public sealed class FileProjectProofSourceContractTests : ProjectProofSourceContract, IDisposable
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(ReadinessJsonContext.Default);
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    protected override IProjectProofSource Create() => new FileProjectProofSource(new FakeSindriHome(_home.Path));

    protected override async Task Seed(long repoId, int number, IReadOnlyList<ProofEntry> entries, CancellationToken cancellationToken)
    {
        var dir = Path.Combine(_home.Path, "reviews", "proofs", repoId.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, number.ToString(CultureInfo.InvariantCulture) + ".json"), AwJson.Serialize<ProofEntry[]>([.. entries], _json), cancellationToken);
    }
}
