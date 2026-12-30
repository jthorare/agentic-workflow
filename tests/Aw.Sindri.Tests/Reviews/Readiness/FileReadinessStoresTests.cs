using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Infrastructure.Reviews.Readiness;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Reviews.Readiness;

/// <summary>The readiness decision record (append-only, owner-only JSON lines) and the policy file, on a temp Sindri home.</summary>
public sealed class FileReadinessStoresTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    private string DecisionsFile => Path.Combine(_home.Path, "reviews", "readiness", "decisions.jsonl");

    private string PolicyFile => Path.Combine(_home.Path, "reviews", "readiness-policy.json");

    private static ReadinessDecision Decision(string digest) =>
        new(digest, 4242, 7, new string('b', 40), new string('c', 40), new string('a', 40), new string('d', 64), 1, Ready: false, [new ReadinessHold("THREADS-UNRESOLVED", "author", "resolve", "1 open")], "obs", BotVerdict: null, new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

    // review of #5406: two CLI processes deciding the same input at once; each store stands in for one process
    [Fact, Trait("Lane", "integration")]
    public async Task Two_writers_on_one_home_append_one_input_once()
    {
        var ct = TestContext.Current.CancellationToken;
        using var a = new FileReadinessDecisions(new FakeSindriHome(_home.Path));
        using var b = new FileReadinessDecisions(new FakeSindriHome(_home.Path));

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(async () => await (i % 2 == 0 ? a : b).Append(Decision("same"), ct), ct)));

        _ = Assert.Single(await File.ReadAllLinesAsync(DecisionsFile, ct));
        _ = Assert.Single(results, r => r.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Decisions_append_once_per_input_digest_and_never_rewrite()
    {
        var store = new FileReadinessDecisions(new FakeSindriHome(_home.Path));
        var ct = TestContext.Current.CancellationToken;

        var first = await store.Append(Decision("digest-1"), ct);
        var again = await store.Append(Decision("digest-1"), ct);
        var second = await store.Append(Decision("digest-2"), ct);
        var lines = await File.ReadAllLinesAsync(DecisionsFile, ct);

        Assert.True(first.Value);
        Assert.False(again.Value);
        Assert.True(second.Value);
        Assert.Equal(2, lines.Length);
        Assert.Contains("digest-1", lines[0], StringComparison.Ordinal);
        Assert.Contains("THREADS-UNRESOLVED", lines[0], StringComparison.Ordinal);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(DecisionsFile));
        }
    }

    [Fact, Trait("Lane", "integration")]
    public async Task No_policy_file_is_the_unconfigured_policy()
    {
        var policy = await new FileReadinessPolicySource(new FakeSindriHome(_home.Path)).Read(TestContext.Current.CancellationToken);

        Assert.Equal(ReadinessPolicy.Unconfigured, policy.Value);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_policy_file_is_read()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PolicyFile)!);   // why: the path always has a directory
        await File.WriteAllTextAsync(PolicyFile, "{\"revision\":3,\"botAccountIds\":[900],\"cleanFormats\":[\"^clean$\"]}", TestContext.Current.CancellationToken);

        var policy = await new FileReadinessPolicySource(new FakeSindriHome(_home.Path)).Read(TestContext.Current.CancellationToken);

        Assert.Equal(3, policy.Value.Revision);
        Assert.Equal([900L], policy.Value.BotAccountIds);
        Assert.Equal(["^clean$"], policy.Value.CleanFormats);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("not json")]
    [InlineData("{\"revision\":0,\"botAccountIds\":[900],\"cleanFormats\":[\"^clean$\"]}")]
    [InlineData("{\"revision\":1,\"botAccountIds\":[-1],\"cleanFormats\":[\"^clean$\"]}")]
    [InlineData("{\"revision\":1,\"botAccountIds\":[900],\"cleanFormats\":[\"(unclosed\"]}")]
    public async Task An_invalid_policy_file_is_SND_READY_001(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PolicyFile)!);   // why: the path always has a directory
        await File.WriteAllTextAsync(PolicyFile, text, TestContext.Current.CancellationToken);

        var policy = await new FileReadinessPolicySource(new FakeSindriHome(_home.Path)).Read(TestContext.Current.CancellationToken);

        Assert.Equal(SindriErrors.ReadyPolicyInvalid.Code, policy.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_stub_proof_reader_says_it_is_unavailable()
    {
        var ct = TestContext.Current.CancellationToken;

        var proof = await new UnavailableProjectProofReader().Read(new ProjectProofRequest(4242, 7, "b", "c", "a", "d"), ct);

        Assert.Equal(SindriErrors.ReadyProofUnavailable.Code, proof.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Brief_and_proof_file_sources_read_valid_files_and_hold_on_missing_or_invalid_ones()
    {
        var ct = TestContext.Current.CancellationToken;
        var home = new FakeSindriHome(_home.Path);
        var request = new ProjectProofRequest(4242, 7, new string('b', 40), new string('c', 40), new string('a', 40), "sha256:" + new string('d', 64));
        var briefSource = new FileProjectBriefSource(home);
        var proofSource = new FileProjectProofSource(home);

        Assert.Equal(SindriErrors.ReadyProofUnavailable.Code, (await briefSource.Read(request, ct)).Error.Code);
        Assert.Equal(SindriErrors.ReadyProofUnavailable.Code, (await proofSource.Read(request, ct)).Error.Code);

        var briefPath = Path.Combine(_home.Path, "reviews", "briefs", "4242", "7.json");
        var proofPath = Path.Combine(_home.Path, "reviews", "proofs", "4242", "7.json");
        Directory.CreateDirectory(Path.GetDirectoryName(briefPath)!);   // why: the path always has a directory
        Directory.CreateDirectory(Path.GetDirectoryName(proofPath)!);   // why: the path always has a directory
        await File.WriteAllTextAsync(briefPath, "{\"scopeDigest\":\"s1\",\"amendmentDigest\":\"s1\",\"approvedSourceDigest\":\"s1\",\"requirements\":[]}", ct);
        await File.WriteAllTextAsync(proofPath, "not json", ct);
        Assert.Equal(SindriErrors.ReadyProofUnavailable.Code, (await briefSource.Read(request, ct)).Error.Code);
        Assert.Equal(SindriErrors.ReadyProofUnavailable.Code, (await proofSource.Read(request, ct)).Error.Code);

        await File.WriteAllTextAsync(briefPath, "{\"scopeDigest\":\"s1\",\"amendmentDigest\":\"s1\",\"approvedSourceDigest\":\"s1\",\"requirements\":[{\"requirement\":\"REQ-1\",\"owner\":\"src/app.cs\"}]}", ct);
        await File.WriteAllTextAsync(proofPath, "[{\"requirement\":\"REQ-1\",\"origin\":\"ThisPull\",\"pullLink\":\"acme/widgets#7\",\"head\":\"" + request.Head + "\",\"mergeBase\":\"" + request.MergeBase + "\",\"scopeDigest\":\"s1\",\"artifactDigests\":[\"sha256:abc\"],\"readable\":true,\"passed\":true}]", ct);
        var brief = await briefSource.Read(request, ct);
        var entries = await proofSource.Read(request, ct);

        Assert.Equal(("s1", "REQ-1"), (brief.Value.ScopeDigest, Assert.Single(brief.Value.Requirements).Requirement));
        Assert.Equal(("REQ-1", ProofOrigin.ThisPull, true), (Assert.Single(entries.Value).Requirement, entries.Value[0].Origin, entries.Value[0].Passed));
    }
}
