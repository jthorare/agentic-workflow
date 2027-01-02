using Aw.Kernel.Testing;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.FixProofs;

/// <summary>The cleanup of old proof screenshots: it stays inside its folders, follows no link and leaves every text.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class ProofArtifactRetentionTests : IDisposable
{
    private static readonly BoardCardId _card = BoardCardId.From("crd-a");
    private static readonly DateTimeOffset _limit = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly TempHome _home = new();
    private readonly TempHome _state = new();
    private readonly TempHome _outside = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _home.Dispose();
        _state.Dispose();
        _outside.Dispose();
    }

    [Fact]
    public async Task Old_screenshots_go_and_new_ones_and_texts_stay()
    {
        var pack = Path.Combine(_state.Path, "acme-web", "verification", "20261001-login");
        var old = Write(Path.Combine(pack, "shots", "after.png"), age: 31);
        var recent = Write(Path.Combine(pack, "shots", "new.png"), age: -1);
        var text = Write(Path.Combine(pack, "pack.json"), age: 31);
        var staged = Write(Path.Combine(_home.Path, "proofs", "staging", "run-1", "before.PNG"), age: 31);
        var elsewhere = Write(Path.Combine(_state.Path, "acme-web", "plans", "mockup.png"), age: 31);

        Assert.Equal(2, await Delete());

        Assert.Equal((false, false), (File.Exists(old), File.Exists(staged)));
        Assert.All([recent, text, elsewhere], static path => Assert.True(File.Exists(path), path));
        Assert.Equal(0, await Delete());
    }

    [Fact]
    public async Task No_link_leads_the_cleanup_out_of_its_folders()
    {
        var precious = Write(Path.Combine(_outside.Path, "holiday.png"), age: 31);
        var packs = Directory.CreateDirectory(Path.Combine(_state.Path, "acme-web", "verification")).FullName;
        _ = Directory.CreateSymbolicLink(Path.Combine(packs, "planted"), _outside.Path);
        _ = File.CreateSymbolicLink(Path.Combine(packs, "planted.png"), precious);
        _ = Directory.CreateSymbolicLink(Path.Combine(_state.Path, "linked-repo"), _outside.Path);
        _ = Write(Path.Combine(_outside.Path, "verification", "other.png"), age: 31);
        _ = Directory.CreateDirectory(Path.Combine(_state.Path, "third"));
        _ = Directory.CreateSymbolicLink(Path.Combine(_state.Path, "third", "verification"), _outside.Path);

        Assert.Equal(0, await Delete());

        Assert.True(File.Exists(precious));
        Assert.True(File.Exists(Path.Combine(_outside.Path, "verification", "other.png")));
    }

    [Fact]
    public async Task A_proof_keeps_its_values_and_says_that_its_picture_is_gone()
    {
        using var store = new FileProofStore(new FakeSindriHome(_home.Path));
        var check = FrozenProofCheck.Of(_card, """{"steps":["1"]}""", KnownInstants.Epoch, "agent");
        var outcome = new ProofOutcome("Smaller", "KB", "65.8", "9.4", "-86%", "stdout", ProofOutcomeKind.Objective);
        var proof = new FixProof(_card, check.Hash, new string('a', 40), new string('b', 40), KnownInstants.Epoch, ProofVerdict.CantTell, "why",
            [new ProofRun(ProofSide.Old, 1, ProofAnswer.Failed, "step")], [ProofSide.New])
        { Outcomes = [outcome] };
        Assert.True((await store.Freeze(check, Token)).IsSuccess);
        Assert.True((await store.Add(proof, new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.New] = new byte[] { 1 } }, Token)).IsSuccess);
        Assert.False((await store.History(_card, Token)).Value.Newest!.ArtifactPruned);
        File.SetLastWriteTimeUtc(Path.Combine(_home.Path, "proofs", "cards", _card.Value, "new.png"), _limit.UtcDateTime.AddDays(-1));

        Assert.Equal(1, await Delete());

        var kept = (await store.History(_card, Token)).Value.Newest!;
        Assert.True(kept.ArtifactPruned);
        Assert.Equal([outcome], kept.Outcomes);
        Assert.Null((await store.Picture(_card, ProofSide.New, Token)).Value);
    }

    [Fact]
    public void The_cleanup_runs_every_day_without_a_profile_entry()
    {
        var builtIn = Assert.Single(new ServiceCollection().AddFixProofs().Where(static d => d.ServiceType == typeof(BuiltInService)).Select(static d => (BuiltInService)d.ImplementationInstance!));

        Assert.Equal(("proof-images-expire", TimeSpan.FromDays(1)), (builtIn.Name.Value, builtIn.Cadence.Interval));
    }

    private async Task<int> Delete() =>
        (await new ProofArtifactRetention(new FakeSindriHome(_home.Path), _state.Path, NullLogger<ProofArtifactRetention>.Instance).DeleteBefore(_limit, Token)).Value;

    private static string Write(string path, int age)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        File.SetLastWriteTimeUtc(path, _limit.UtcDateTime.AddDays(-age));
        return path;
    }
}
