using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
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

    [Fact]
    public async Task Evidence_names_only_files_that_sindri_keeps_inside_the_proofs_folder()
    {
        var home = new FakeSindriHome(_home.Path);
        using var store = new FileProofStore(home);
        Assert.True((await new FileProofPacks(home, new ProofAttestationKey()).Stage(_card, new string('b', 40), "run", "{}"u8.ToArray(), Token)).IsSuccess);
        var folder = Path.Combine(_home.Path, "proofs", "staging", "run");
        _ = File.CreateSymbolicLink(Path.Combine(folder, "link.json"), Path.Combine(folder, "pack.json"));
        var cards = Path.Combine(_home.Path, "proofs", "cards", _card.Value);
        _ = Directory.CreateDirectory(cards);
        await File.WriteAllBytesAsync(Path.Combine(cards, "new.png"), [1], Token);
        await File.WriteAllBytesAsync(Path.Combine(cards, "visual-home-after.png"), [1], Token);
        static ProofOutcome Of(string reference) => new("Size", "KB", "65.8", "9.4", "-86%", reference, ProofOutcomeKind.Objective);
        var proof = Proof("verified", [ProofSide.New]) with
        {
            Kind = ProofKind.VerificationPack,
            Provenance = "sindri:run",
            PackDigest = "sha256:" + new string('a', 64),
            Outcomes = [Of("pack.json"), Of("pack.json"), Of("after.png"), Of("before.png"), Of("link.json"), Of("shots/gone.png"), Of("visual-home-after.png")],
            VisualBaselines = [new ProofVisualBaselineSummary("home", DiffScore: null, 0, "looks-right")],
        };

        var found = store.Evidence(proof);

        Assert.Equal(["pack.json", "after.png", "before.png", "link.json", "shots/gone.png", "visual-home-after.png"], found.Select(static e => e.Ref), StringComparer.Ordinal);
        Assert.Equal([Path.Combine(folder, "pack.json"), Path.Combine(cards, "new.png"), null, null, null, Path.Combine(cards, "visual-home-after.png")], found.Select(static e => e.Path), StringComparer.Ordinal);
        Assert.All(found, e => Assert.True(e.Path?.StartsWith(e.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ?? true));
    }

    [Fact]
    public async Task A_pack_must_match_the_staged_bytes_card_head_and_runner()
    {
        var folder = Path.Combine(_home.Path, "proofs", "staging", "run");
        _ = Directory.CreateDirectory(folder);
        var proof = Proof("verified", []) with
        {
            Kind = ProofKind.VerificationPack,
            Provenance = "sindri:run",
            Runs = [],
            Verdict = ProofVerdict.Fixed,
            Outcomes = [new ProofOutcome("Size", "KB", "65.8", "9.4", "-86%", "pack.json", ProofOutcomeKind.Objective)],
        };
        var json = $$"""{"schema":"evidence-pack/v1","card_id":"{{_card.Value}}","head":"{{proof.NewCommit}}","verdict":"PASS","outcomes":[{"headline":"Size","metric":"KB","before":"65.8","after":"9.4","delta":"-86%","evidenceRef":"pack.json","kind":"objective","shape":"metricDelta","improved":true}]}""";
        var key = new ProofAttestationKey();
        var packs = new FileProofPacks(new FakeSindriHome(_home.Path), key);
        Assert.True((await packs.Stage(_card, proof.NewCommit, "run", Encoding.UTF8.GetBytes(json), Token)).IsSuccess);
        proof = proof with { PackDigest = "sha256:" + FrozenProofCheck.HashOf(json) };
        using var store = new FileProofStore(new FakeSindriHome(_home.Path), ledger: null, key);
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>>();
        var commit = new ProofCommit("mismatch", static (_, _) => throw new InvalidOperationException("Rejected packs must not reach the ledger"));
        foreach (var (original, changed) in new[] { (_card.Value, "crd-other"), ("PASS", "FAIL"), ("9.4", "8.3") })
        {
            var altered = json.Replace(original, changed, StringComparison.Ordinal);
            await File.WriteAllTextAsync(Path.Combine(folder, "pack.json"), altered, Token);
            var matchingDigest = proof with { PackDigest = "sha256:" + FrozenProofCheck.HashOf(altered) };
            Assert.Equal("SND-PROOF-007", (await store.Add(matchingDigest, pictures, commit, Token)).Error.Code);
            Assert.Empty((await store.History(_card, Token)).Value.Proofs);
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "pack.json"), json + " ", Token);
        Assert.Equal("SND-PROOF-007", (await store.Add(proof, pictures, Token)).Error.Code);
        Assert.Empty((await store.History(_card, Token)).Value.Proofs);
        await File.WriteAllTextAsync(Path.Combine(folder, "pack.json"), json, Token);
        Assert.Equal("SND-PROOF-007", (await store.Add(proof with { PackDigest = "bad" }, pictures, Token)).Error.Code);
        Assert.Equal("SND-PROOF-007", (await store.Add(proof with { NewCommit = new string('d', 40) }, pictures, Token)).Error.Code);
        Assert.Equal("SND-PROOF-007", (await store.Add(proof with { Provenance = "sindri:../run" }, pictures, Token)).Error.Code);
        Assert.Equal("SND-PROOF-008", (await store.Add(proof with { Outcomes = [] }, pictures, Token)).Error.Code);
        Assert.Equal("SND-PROOF-007", (await AfterRestart(proof, pictures)).Error.Code);
        _ = (await store.Add(proof, pictures, Token)).Value;
        Assert.Equal(proof.PackDigest, (await store.History(_card, Token)).Value.Newest!.PackDigest);
    }

    // the same files, signed by nobody this process knows: what a program of the same user could plant
    private async Task<Result<Unit>> AfterRestart(FixProof proof, Dictionary<ProofSide, ReadOnlyMemory<byte>> pictures)
    {
        using var restarted = new FileProofStore(new FakeSindriHome(_home.Path), ledger: null, new ProofAttestationKey());
        return await restarted.Add(proof, pictures, Token);
    }

    [Fact]
    public async Task A_failed_commit_does_not_replace_the_previous_proof_or_picture()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        _ = (await store.Freeze(FrozenProofCheck.Of(_card, """{"steps":["ü"]}""", KnownInstants.Epoch, "agent"), Token)).Value;
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.New] = new byte[] { 1 } };
        _ = (await store.Add(Proof("before", [ProofSide.New]), pictures, Token)).Value;
        var refused = new ProofCommit("test", static (_, _) => ValueTask.FromResult<Result<Unit>>(SindriErrors.EngineUnavailable.With("down")));
        pictures[ProofSide.New] = new byte[] { 2 };
        Assert.True((await store.Add(Proof("after", [ProofSide.New]), pictures, refused, Token)).IsError);
        Assert.Equal("before", Assert.Single((await store.History(_card, Token)).Value.Proofs).Reason);
        Assert.Equal([1], (await store.Picture(_card, ProofSide.New, Token)).Value!.Value.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restart_resolves_interrupted_publication_from_the_ledger(bool committed)
    {
        var slice = new SliceHarness();
        var grant = await slice.HoldLease();
        var home = new FakeSindriHome(_home.Path);
        var check = FrozenProofCheck.Of(_card, """{"steps":["ü"]}""", KnownInstants.Epoch, "agent");
        var proof = Proof("staged", [ProofSide.New]);
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.New] = new byte[] { 3 } };
        var key = $"{EventTypes.BoardCardProofRecorded}:{_card.Value}:{proof.NewCommit}:{proof.CheckHash}";
        var commit = new ProofCommit(key, async (clean, ct) =>
        {
            if (committed)
            {
                var payload = new BoardCardProofRecorded(clean.Card, BoardId.From("brd-proof"), clean.Kind, clean.NewCommit, clean.CheckHash,
                    clean.Verdict, PrimaryOutcome: null, 0, 0, HasPictures: true, "proofs.jsonl", "sindri:fix-check", NeedsSubjectiveSignoff: false, SubjectiveApprovedBy: null, SubjectiveApprovedAt: null, "host:sindri");
                _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.BoardCardProofRecorded, payload, key), grant, ct)).Value;
            }

            throw new OperationCanceledException();
        });
        using (var first = new FileProofStore(home, slice.Store))
        {
            _ = (await first.Freeze(check, Token)).Value;
            _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await first.Add(proof, pictures, commit, Token));
        }

        using var next = new FileProofStore(home, slice.Store);
        Assert.Equal(committed, (await next.Picture(_card, ProofSide.New, Token)).Value.HasValue);
        Assert.Equal(committed ? 1 : 0, (await next.History(_card, Token)).Value.Proofs.Count);
        Assert.False(File.Exists(Path.Combine(_home.Path, "proofs", "cards", _card.Value, "pending")));
    }

    [Fact]
    public async Task Both_the_staged_history_and_the_ledger_callback_receive_redacted_text()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        _ = (await store.Freeze(FrozenProofCheck.Of(_card, """{"steps":["ü"]}""", KnownInstants.Epoch, "agent"), Token)).Value;
        var token = "ghp_" + new string('a', 36);
        var metric = new ProofOutcome(token, "Size", "65", "9", "-56", "report.txt", ProofOutcomeKind.Objective);
        var proof = Proof("test", []) with { Outcomes = [metric] };
        FixProof? sent = null;
        var commit = new ProofCommit("safe", (clean, _) =>
        {
            sent = clean;
            return ValueTask.FromResult<Result<Unit>>(Unit.Value);
        });
        var pictures = new Dictionary<ProofSide, ReadOnlyMemory<byte>>();
        _ = (await store.Begin(_card, proof.At, Token)).Value;
        _ = (await store.Add(proof, pictures, commit, Token)).Value;
        Assert.NotNull(sent);
        var headline = Assert.Single(sent.Outcomes).Headline;
        Assert.DoesNotContain(token, headline, StringComparison.Ordinal);
        _ = (await store.Begin(_card, proof.At, Token)).Value;
        _ = (await store.Add(proof, pictures, commit with { Reuse = true }, Token)).Value;
        var history = (await store.History(_card, Token)).Value;
        Assert.Equal(headline, Assert.Single(Assert.Single(history.Proofs).Outcomes).Headline);
        Assert.Equal(new ProofTally(2, 0, 0, 0), ProofTally.Of(history));
    }

    private static FixProof Proof(string reason, IReadOnlyList<ProofSide> pictures) =>
        new(_card, FrozenProofCheck.HashOf("""{"steps":["ü"]}"""), new string('a', 40), new string('b', 40), KnownInstants.Epoch, ProofVerdict.CantTell, reason, [new ProofRun(ProofSide.Old, 1, ProofAnswer.Failed, "step 2")], pictures) { Steps = ["1. Open /"], OldNamedBy = "human:cli" };
}
