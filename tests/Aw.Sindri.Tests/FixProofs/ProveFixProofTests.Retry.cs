using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Tests.FixProofs;

public sealed partial class ProveFixProofTests
{
    [Fact]
    public async Task A_retry_must_still_match_the_check_after_the_last_run()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _ = (await Prove(card)).Value;
        _checks.Before = () =>
        {
            if (_checks.Scripts.Count == 11)
            {
                _store.Held = FrozenProofCheck.Of(card, Script + " ", KnownInstants.Epoch, "agent");
            }
        };

        Assert.Equal("SND-PROOF-001", (await Prove(card)).Error.Code);
        _ = Assert.Single((await _store.History(card, Token)).Value.Proofs);
    }

    [Fact]
    public async Task A_different_old_commit_is_a_new_comparison_even_if_the_verdict_matches()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _ = (await Prove(card)).Value;
        var ancestor = new string('0', 40);
        _ = _apps.At(ancestor, new Uri("http://127.0.0.1:1001"));
        var next = (await Prove(card, ancestor)).Value.Proof;
        Assert.Equal(ancestor, next.OldCommit);
        Assert.Equal(ProofVerdict.Fixed, next.Verdict);
    }

    [Fact]
    public async Task Restoring_a_shorter_file_cannot_reuse_an_earlier_ledger_key()
    {
        var card = await Card();
        _ = await Freeze(card, Script);
        _checks.On(1002, ProofAnswer.Failed);
        var failed = (await Prove(card)).Value.Proof.Verdict;
        Assert.NotEqual(ProofVerdict.Fixed, failed);
        _checks.On(1002, ProofAnswer.Passed);
        Assert.Equal(ProofVerdict.Fixed, (await Prove(card)).Value.Proof.Verdict);

        _store.RestoreFirst();
        _checks.On(1002, ProofAnswer.Failed);
        Assert.Equal(failed, (await Prove(card)).Value.Proof.Verdict);
        await _rig.H.Rebuild();
        Assert.Equal(failed, (await _rig.H.Detail(card)).Card.ProofSummary?.Verdict);
        Assert.Equal(3, _rig.H.Boards.Slice.Store.Events.Count(static e => e.Envelope.Type == EventTypes.BoardCardProofRecorded));
    }
}
