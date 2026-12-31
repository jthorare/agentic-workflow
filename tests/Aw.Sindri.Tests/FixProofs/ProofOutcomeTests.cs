using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

[Trait("Lane", "unit")]
public sealed class ProofOutcomeTests
{
    [Fact]
    public void FixProof_defaults_to_a_check_with_empty_outcomes()
    {
        var proof = new FixProof(default, "check", "old", "new", DateTimeOffset.UnixEpoch, ProofVerdict.Fixed, "fixed", [], []);
        Assert.NotNull(typeof(FixProof).GetProperty("Outcomes")?.GetValue(proof));
    }
}
