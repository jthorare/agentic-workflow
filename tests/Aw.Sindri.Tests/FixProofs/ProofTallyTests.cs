using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The card says how often it was checked (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed class ProofTallyTests
{
    [Fact]
    public void It_counts_every_start_and_every_other_verdict()
    {
        FixProof[] proofs = [Proof(ProofVerdict.StillThere, 'b'), Proof(ProofVerdict.ComesAndGoes, 'c'), Proof(ProofVerdict.Fixed, 'c')];

        Assert.Equal(new ProofTally(Times: 5, Others: 2, OthersHere: 1, WithoutVerdict: 2), ProofTally.Of(new ProofHistory(proofs, Starts: 5)));
        Assert.Equal(new ProofTally(Times: 1, Others: 0, OthersHere: 0, WithoutVerdict: 1), ProofTally.Of(new ProofHistory([], Starts: 1)));
    }

    private static FixProof Proof(ProofVerdict verdict, char commit) =>
        new(BoardCardId.From("crd-a"), "d", new string('a', 40), new string(commit, 40), KnownInstants.Epoch, verdict, "why", [], []);
}
