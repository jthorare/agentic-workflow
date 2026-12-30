using System.Text.Json;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Infrastructure.Reviews.Readiness;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// 'sindri review readiness &lt;link&gt; [--json]' as Program runs it (issue 5222, PR 2): in process over a fake forge and the real
/// file stores in a temp home, with no control plane. Exit 0 ready, 1 held (each hold on its own line with who acts next), 2 error.
/// </summary>
[Collection(ProcessEnvironment.Name)]
public sealed class ReviewReadinessCommandTests : IDisposable
{
    private const string Link = "https://github.com/acme/widgets/pull/7";
    private const string Clean = "Bugbot reviewed your changes and found no bugs!";
    private static readonly string _head = new('a', 40);
    private static readonly string _base = new('b', 40);
    private static readonly string _mergeBase = new('c', 40);
    private static readonly string _scope = "sha256:" + new string('1', 64);
    private readonly TempHome _home = new();
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();
    private readonly TextWriter _consoleOut = Console.Out;
    private readonly TextWriter _consoleError = Console.Error;
    private readonly FakePullRequests _pulls = new(["github.com"]);

    public ReviewReadinessCommandTests()
    {
        Console.SetOut(_out);
        Console.SetError(_error);
        _ = _pulls.Add(new PullRepo("github.com", "acme", "widgets"), 7, "feature", _head);
        _pulls.Observations[Link] = new ObservedPull(
            new ObservedPullTarget(4242, Link, 7, "main", _base, _mergeBase, _head, Open: true, Draft: true, Mergeable: true),
            Complete: true,
            [],
            [11, 12],
            [],
            [],
            [new ObservedPullCheck("build", IsStatus: false, 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            "obs-1");
    }

    public void Dispose()
    {
        Console.SetOut(_consoleOut);
        Console.SetError(_consoleError);
        _home.Dispose();
    }

    private string? Environment(string name) => name switch { "AW_SINDRI_HOME" => _home.Path, _ => null };

    private Task<int> Run(params string[] args) =>
        CommandTable.Run(args, Environment, TimeProvider.System, services => services.AddSingleton<IPullRequests>(_pulls));

    private async Task SeedCleanInputs(bool withProof)
    {
        var ct = TestContext.Current.CancellationToken;
        _pulls.Observations[Link] = new ObservedPull(
            new ObservedPullTarget(4242, Link, 7, "main", _base, _mergeBase, _head, Open: true, Draft: true, Mergeable: true),
            Complete: true,
            [],
            [],
            [new ObservedPullReview(1, "COMMENTED", _head, new ObservedPullActor(900, "checker[bot]", IsBot: true, AppId: null), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), Clean, "body-1", Url: null)],
            [],
            [new ObservedPullCheck("build", IsStatus: false, 15368, "success")],
            new ObservedPullPolicy(Known: true, [new ObservedPullRequirement("build", 15368)]),
            "obs-clean");
        var reviewsDir = Path.Combine(_home.Path, "reviews");
        Directory.CreateDirectory(reviewsDir);
        await File.WriteAllTextAsync(Path.Combine(reviewsDir, "readiness-policy.json"), "{\"revision\":1,\"botAccountIds\":[900],\"cleanFormats\":[\"^Bugbot reviewed your changes and found no bugs!$\"]}", ct);
        var diff = PullDiff.Digest((await _pulls.Files(Link, ct)).Value) ?? string.Empty;
        using var receipts = new FileReviewReceipts(new FakeSindriHome(_home.Path));
        _ = await receipts.Append(new ReviewReceipt(4242, 7, _base, _mergeBase, _head, diff, "reviewer-session", "receipt-1", AuthorsVerified: true), ct);
        if (withProof)
        {
            await SeedProofFiles(ct);
        }
    }

    private async Task SeedProofFiles(CancellationToken ct, string? briefJson = null, string? proofJson = null)
    {
        var briefsDir = Path.Combine(_home.Path, "reviews", "briefs", "4242");
        var proofsDir = Path.Combine(_home.Path, "reviews", "proofs", "4242");
        Directory.CreateDirectory(briefsDir);
        Directory.CreateDirectory(proofsDir);
        var defaultBrief = "{\"scopeDigest\":\"" + _scope + "\",\"amendmentDigest\":\"" + _scope + "\",\"approvedSourceDigest\":\"" + _scope + "\",\"requirements\":[{\"requirement\":\"REQ-1\",\"owner\":\"src/notes/save.cs\"}]}";
        var defaultProof = "[{\"requirement\":\"REQ-1\",\"origin\":\"ThisPull\",\"pullLink\":\"acme/widgets#7\",\"head\":\"" + _head + "\",\"mergeBase\":\"" + _mergeBase + "\",\"scopeDigest\":\"" + _scope + "\",\"artifactDigests\":[\"sha256:" + new string('e', 64) + "\"],\"readable\":true,\"passed\":true}]";
        await File.WriteAllTextAsync(Path.Combine(briefsDir, "7.json"), briefJson ?? defaultBrief, ct);
        await File.WriteAllTextAsync(Path.Combine(proofsDir, "7.json"), proofJson ?? defaultProof, ct);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_held_pull_request_exits_1_and_names_each_hold_with_who_acts_next()
    {
        var code = await Run("review", "readiness", Link);

        Assert.Equal(1, code);
        var text = _out.ToString();
        Assert.StartsWith("held: " + Link + " at aaaaaaaaaaaa, policy revision 0\n", text, StringComparison.Ordinal);
        Assert.Contains("THREADS-UNRESOLVED (author): resolve every open review thread. Seen: 2 open review threads\n", text, StringComparison.Ordinal);
        Assert.Contains("BOT-POLICY-UNCONFIGURED (owner): ", text, StringComparison.Ordinal);
        Assert.EndsWith("recorded: new\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain(_pulls.Calls, c => c is not ("Observe" or "Files"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pull_request_with_a_green_proof_and_valid_review_receipt_exits_0_and_answers_ready()
    {
        await SeedCleanInputs(withProof: true);

        var code = await Run("review", "readiness", Link);

        Assert.Equal(0, code);
        var text = _out.ToString();
        Assert.StartsWith("ready: " + Link + " at aaaaaaaaaaaa, policy revision 1\n", text, StringComparison.Ordinal);
        Assert.EndsWith("recorded: new\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain(_pulls.Calls, c => c is not ("Observe" or "Files"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pull_request_without_a_proof_holds_on_SND_READY_002_and_never_writes_to_the_forge()
    {
        await SeedCleanInputs(withProof: false);

        var code = await Run("review", "readiness", Link, "--json");

        Assert.Equal(1, code);
        using var json = JsonDocument.Parse(_out.ToString());
        var decision = json.RootElement.GetProperty("decision");
        Assert.False(decision.GetProperty("ready").GetBoolean());
        var hold = Assert.Single(decision.GetProperty("holds").EnumerateArray());
        Assert.Equal("PROOF-READER-UNAVAILABLE", hold.GetProperty("code").GetString());
        Assert.Equal("SND-READY-002", hold.GetProperty("detail").GetString());
        Assert.DoesNotContain(_pulls.Calls, c => c is not ("Observe" or "Files"));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("undefined-origin")]
    [InlineData("null-entry")]
    [InlineData("null-artifact")]
    [InlineData("blank-artifact")]
    public async Task An_invalid_proof_entry_holds_on_SND_READY_002_through_the_command(string variant)
    {
        await SeedCleanInputs(withProof: false);
        var proofJson = variant switch
        {
            "undefined-origin" => "[{\"requirement\":\"REQ-1\",\"origin\":99,\"pullLink\":\"acme/widgets#7\",\"head\":\"" + new string('0', 40) + "\",\"mergeBase\":\"" + _mergeBase + "\",\"scopeDigest\":\"" + _scope + "\",\"artifactDigests\":[\"sha256:" + new string('e', 64) + "\"],\"readable\":true,\"passed\":true}]",
            "null-entry" => "[null]",
            "null-artifact" => "[{\"requirement\":\"REQ-1\",\"origin\":\"ThisPull\",\"pullLink\":\"acme/widgets#7\",\"head\":\"" + _head + "\",\"mergeBase\":\"" + _mergeBase + "\",\"scopeDigest\":\"" + _scope + "\",\"artifactDigests\":[null],\"readable\":true,\"passed\":true}]",
            _ => "[{\"requirement\":\"REQ-1\",\"origin\":\"ThisPull\",\"pullLink\":\"acme/widgets#7\",\"head\":\"" + _head + "\",\"mergeBase\":\"" + _mergeBase + "\",\"scopeDigest\":\"" + _scope + "\",\"artifactDigests\":[\"   \"],\"readable\":true,\"passed\":true}]",
        };
        await SeedProofFiles(TestContext.Current.CancellationToken, proofJson: proofJson);

        var code = await Run("review", "readiness", Link, "--json");

        Assert.Equal(1, code);
        using var json = JsonDocument.Parse(_out.ToString());
        var decision = json.RootElement.GetProperty("decision");
        Assert.False(decision.GetProperty("ready").GetBoolean());
        var hold = Assert.Single(decision.GetProperty("holds").EnumerateArray());
        Assert.Equal("SND-READY-002", hold.GetProperty("detail").GetString());
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("empty-requirements")]
    [InlineData("blank-digest")]
    public async Task An_invalid_brief_holds_on_SND_READY_002_through_the_command(string variant)
    {
        await SeedCleanInputs(withProof: false);
        var briefJson = variant == "empty-requirements"
            ? "{\"scopeDigest\":\"" + _scope + "\",\"amendmentDigest\":\"" + _scope + "\",\"approvedSourceDigest\":\"" + _scope + "\",\"requirements\":[]}"
            : "{\"scopeDigest\":\" \",\"amendmentDigest\":\"" + _scope + "\",\"approvedSourceDigest\":\"" + _scope + "\",\"requirements\":[{\"requirement\":\"REQ-1\",\"owner\":\"src/notes/save.cs\"}]}";
        await SeedProofFiles(TestContext.Current.CancellationToken, briefJson: briefJson, proofJson: "[]");

        var code = await Run("review", "readiness", Link, "--json");

        Assert.Equal(1, code);
        using var json = JsonDocument.Parse(_out.ToString());
        var decision = json.RootElement.GetProperty("decision");
        Assert.False(decision.GetProperty("ready").GetBoolean());
        var hold = Assert.Single(decision.GetProperty("holds").EnumerateArray());
        Assert.Equal("SND-READY-002", hold.GetProperty("detail").GetString());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_same_input_twice_is_recorded_once_and_json_carries_the_decision()
    {
        _ = await Run("review", "readiness", Link);
        _out.GetStringBuilder().Clear();

        var code = await Run("review", "readiness", Link, "--json");

        Assert.Equal(1, code);
        using var json = JsonDocument.Parse(_out.ToString());
        Assert.False(json.RootElement.GetProperty("recorded").GetBoolean());
        var decision = json.RootElement.GetProperty("decision");
        Assert.False(decision.GetProperty("ready").GetBoolean());
        Assert.Equal(4242, decision.GetProperty("repoId").GetInt64());
        Assert.Contains(decision.GetProperty("holds").EnumerateArray(), h => h.GetProperty("code").GetString() == "THREADS-UNRESOLVED");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_link_the_forge_cannot_read_and_bad_arguments_exit_2()
    {
        Assert.Equal(2, await Run("review", "readiness", "https://github.com/acme/widgets/pull/8"));
        Assert.Equal(2, await Run("review", "readiness"));
        Assert.Equal(2, await Run("review", "readiness", Link, "--bogus"));
        Assert.Contains("review readiness <link> [--json]", _error.ToString(), StringComparison.Ordinal);
    }
}
