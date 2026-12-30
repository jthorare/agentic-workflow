using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The checks and proofs on disk: a second process reads what the first one wrote, and a picture is only ever the newest proof's (issue 7049).</summary>
[Lane(TestLane.Integration)]
public sealed class FileProofStoreTests : IDisposable
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-a");
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task A_check_and_its_newest_proof_outlive_the_process()
    {
        var check = FrozenProofCheck.Of(_card, """{"steps":["ü"]}""", KnownInstants.Epoch, "agent");
        var first = Proof("first", [ProofSide.Old, ProofSide.New]);
        var second = Proof("second", [ProofSide.New]);
        using (var store = new FileProofStore(new FakeSindriHome(_home.Path)))
        {
            Assert.Null((await store.Check(_card, Token)).Value);
            Assert.Equal(0, (await store.History(_card, Token)).Value.Starts);
            Assert.True((await store.Begin(_card, KnownInstants.Epoch, Token)).IsSuccess);
            Assert.True((await store.Begin(_card, KnownInstants.Epoch, Token)).IsSuccess);
            Assert.True((await store.Freeze(check, Token)).IsSuccess);
            Assert.True((await store.Add(first, new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.Old] = new byte[] { 1 }, [ProofSide.New] = new byte[] { 2 } }, Token)).IsSuccess);
            Assert.True((await store.Add(second, new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.New] = new byte[] { 3 } }, Token)).IsSuccess);
        }

        using var next = new FileProofStore(new FakeSindriHome(_home.Path));
        Assert.Equal(check, (await next.Check(_card, Token)).Value);
        var history = (await next.History(_card, Token)).Value;
        Assert.Equal((2, 2), (history.Proofs.Count, history.Starts));
        Assert.Equivalent(second, history.Newest, strict: true);
        Assert.Equal([3], (await next.Picture(_card, ProofSide.New, Token)).Value!.Value.ToArray());
        Assert.Null((await next.Picture(_card, ProofSide.Old, Token)).Value);
        Assert.Null((await next.History(BoardCardId.From("crd-b"), Token)).Value.Newest);
    }

    [Fact]
    public async Task A_file_that_is_no_proof_is_refused()
    {
        var folder = Path.Combine(_home.Path, "proofs", "cards", _card.Value);
        _ = Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "proofs.jsonl"), "{\n", Token);
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));

        Assert.Equal("SND-PROOF-005", (await store.History(_card, Token)).Error.Code);
    }

    [Fact]
    public async Task Changing_the_script_without_its_digest_invalidates_the_check()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        var check = FrozenProofCheck.Of(_card, "original", KnownInstants.Epoch, "agent");
        _ = (await store.Freeze(check, Token)).Value;
        var path = Path.Combine(_home.Path, "proofs", "cards", _card.Value, "check.json");
        var text = await File.ReadAllTextAsync(path, Token);
        await File.WriteAllTextAsync(path, text.Replace("original", "tampered", StringComparison.Ordinal), Token);

        Assert.Equal("SND-PROOF-001", (await store.Check(_card, Token)).Error.Code);
    }

    [Fact]
    public async Task A_replacement_before_append_refuses_the_proof_and_pictures()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        _ = (await store.Freeze(FrozenProofCheck.Of(_card, "other", KnownInstants.Epoch, "agent"), Token)).Value;
        var result = await store.Add(Proof("first", []), new Dictionary<ProofSide, ReadOnlyMemory<byte>>(), Token);

        Assert.Equal("SND-PROOF-001", result.Error.Code);
        Assert.Empty((await store.History(_card, Token)).Value.Proofs);
    }

    [Fact]
    public async Task A_verdict_edited_to_fixed_without_six_matching_runs_is_refused()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        var check = FrozenProofCheck.Of(_card, """{"steps":["ü"]}""", KnownInstants.Epoch, "agent");
        _ = (await store.Freeze(check, Token)).Value;
        _ = (await store.Add(Proof("not enough runs", []), new Dictionary<ProofSide, ReadOnlyMemory<byte>>(), Token)).Value;
        var path = Path.Combine(_home.Path, "proofs", "cards", _card.Value, "proofs.jsonl");
        var text = await File.ReadAllTextAsync(path, Token);
        await File.WriteAllTextAsync(path, text.Replace("cant-tell", "fixed", StringComparison.Ordinal), Token);

        Assert.Equal("SND-PROOF-005", (await store.History(_card, Token)).Error.Code);
    }

    private static FixProof Proof(string reason, IReadOnlyList<ProofSide> pictures) =>
        new(_card, FrozenProofCheck.HashOf("""{"steps":["ü"]}"""), new string('a', 40), new string('b', 40), KnownInstants.Epoch, ProofVerdict.CantTell, reason, [new ProofRun(ProofSide.Old, 1, ProofAnswer.Failed, "step 2")], pictures) { Steps = ["1. Open /"], OldNamedBy = "human:cli" };
}
