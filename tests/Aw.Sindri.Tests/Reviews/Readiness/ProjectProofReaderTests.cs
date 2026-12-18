using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.GetReviewReadiness;

namespace Aw.Sindri.Tests.Reviews.Readiness;

/// <summary>
/// The project proof reader (issue 5222, position 08b): every active requirement of the frozen brief comes back Verified,
/// AssignedElsewhere, Deferred, Stale or Missing with a reason code. Only Verified satisfies; a sibling assignment alone
/// never closes the project. Synthetic data only.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ProjectProofReaderTests
{
    private static readonly string _scope = "sha256:" + new string('1', 64);
    private static readonly string _amended = "sha256:" + new string('2', 64);
    private static readonly string _amendments = "sha256:" + new string('3', 64);
    private static readonly string _head = new('a', 40);
    private static readonly string _base = new('b', 40);
    private static readonly ProjectProofRequest _request = new(RepoId: 7, Number: 12, BaseTip: new string('c', 40), MergeBase: _base, Head: _head, DiffDigest: "sha256:" + new string('d', 64));

    private static ProjectBrief Brief(string? approved = null, Deferral? deferral = null) => new(
        _scope,
        _amendments,
        approved ?? _scope,
        [new("REQ-1", "src/notes/save.cs"), new("REQ-2", "src/notes/conflict.cs", deferral), new("REQ-3", "src/notes/empty.cs")]);

    private static ProofEntry Here(string requirement, string? head = null, string? mergeBase = null, string? scope = null, bool readable = true, string[]? artifacts = null, bool passed = true) =>
        new(requirement, ProofOrigin.ThisPull, "example/notes#12", head ?? _head, mergeBase ?? _base, scope ?? _scope, artifacts ?? ["sha256:" + new string('e', 64)], readable, passed);

    private static ProofEntry Sibling(string requirement, ProofOrigin origin) =>
        new(requirement, origin, "example/notes#13", new string('f', 40), new string('9', 40), _scope, origin == ProofOrigin.MergedSibling ? ["sha256:" + new string('8', 64)] : [], Readable: true, Passed: origin == ProofOrigin.MergedSibling);

    private static Dictionary<string, RequirementProof> Rows(ProjectProof proof) => proof.Requirements.ToDictionary(static r => r.Requirement, StringComparer.Ordinal);

    [Fact]
    public void MissingSiblingCoverage_one_proved_one_assigned_to_a_sibling_one_omitted_leaves_the_project_incomplete()
    {
        var proof = ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1"), Sibling("REQ-2", ProofOrigin.AssignedSibling)]);
        var rows = Rows(proof);

        Assert.Equal(["REQ-1", "REQ-2", "REQ-3"], proof.Requirements.Select(static r => r.Requirement), StringComparer.Ordinal);
        Assert.Equal((RequirementState.Verified, null), (rows["REQ-1"].State, rows["REQ-1"].ReasonCode));
        Assert.Equal((RequirementState.AssignedElsewhere, "PROOF-SIBLING-ONLY", "example/notes#13"), (rows["REQ-2"].State, rows["REQ-2"].ReasonCode, rows["REQ-2"].PullLink));
        Assert.Equal((RequirementState.Missing, "PROOF-MISSING"), (rows["REQ-3"].State, rows["REQ-3"].ReasonCode));
        Assert.Contains(proof.Requirements, static r => r.State != RequirementState.Verified);
    }

    [Fact]
    public void A_sibling_merge_recomputes_combined_coverage_and_its_proof_counts()
    {
        var proof = ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1"), Sibling("REQ-2", ProofOrigin.AssignedSibling), Sibling("REQ-2", ProofOrigin.MergedSibling), Here("REQ-3")]);

        var row = Rows(proof)["REQ-2"];
        Assert.Equal((RequirementState.Verified, "example/notes#13"), (row.State, row.PullLink));
        Assert.Equal(["sha256:" + new string('8', 64)], row.ArtifactDigests);
        Assert.All(proof.Requirements, static r => Assert.Equal(RequirementState.Verified, r.State));
    }

    [Theory]
    [InlineData("head", "PROOF-STALE-HEAD")]
    [InlineData("base", "PROOF-STALE-BASE")]
    [InlineData("scope", "SCOPE-DRIFT")]
    public void Proof_taken_at_another_head_base_or_scope_is_stale(string moved, string code)
    {
        var entry = moved switch
        {
            "head" => Here("REQ-1", head: new string('0', 40)),
            "base" => Here("REQ-1", mergeBase: new string('0', 40)),
            _ => Here("REQ-1", scope: _amended),
        };

        var row = Rows(ProjectCoverage.Compute(_request, Brief(), [entry]))["REQ-1"];

        Assert.Equal((RequirementState.Stale, code), (row.State, row.ReasonCode));
        Assert.False(string.IsNullOrWhiteSpace(row.Reason));
    }

    [Fact]
    public void Unreadable_or_artifact_free_proof_is_missing_not_verified()
    {
        var unreadable = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1", readable: false)]))["REQ-1"];
        var empty = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1", artifacts: [])]))["REQ-1"];

        Assert.Equal((RequirementState.Missing, "PROOF-UNREADABLE"), (unreadable.State, unreadable.ReasonCode));
        Assert.Equal((RequirementState.Missing, "PROOF-MISSING"), (empty.State, empty.ReasonCode));
    }

    [Fact]
    public void A_proof_that_ran_and_failed_at_this_head_is_missing_not_verified()
    {
        var failed = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1", passed: false)]))["REQ-1"];
        var siblingFailed = Rows(ProjectCoverage.Compute(_request, Brief(), [Sibling("REQ-2", ProofOrigin.MergedSibling) with { Passed = false }]))["REQ-2"];

        Assert.Equal((RequirementState.Missing, "PROOF-FAILED"), (failed.State, failed.ReasonCode));
        Assert.Empty(failed.ArtifactDigests);
        Assert.Equal((RequirementState.Missing, "PROOF-FAILED"), (siblingFailed.State, siblingFailed.ReasonCode));
    }

    [Fact]
    public void Any_failing_proof_at_this_head_holds_even_when_another_passed()
    {
        var rerun = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1"), Here("REQ-1", passed: false)]))["REQ-1"];
        var siblingFailed = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-2"), Sibling("REQ-2", ProofOrigin.MergedSibling) with { Passed = false }]))["REQ-2"];
        var staleFailure = Rows(ProjectCoverage.Compute(_request, Brief(), [Here("REQ-1"), Here("REQ-1", head: new string('0', 40), passed: false)]))["REQ-1"];

        Assert.Equal((RequirementState.Missing, "PROOF-FAILED"), (rerun.State, rerun.ReasonCode));
        Assert.Equal((RequirementState.Missing, "PROOF-FAILED"), (siblingFailed.State, siblingFailed.ReasonCode));
        Assert.Equal(RequirementState.Verified, staleFailure.State);
    }

    [Fact]
    public void With_several_proofs_and_none_verified_the_most_severe_reason_is_reported()
    {
        var entries = new[] { Here("REQ-1", artifacts: []), Here("REQ-1", readable: false), Here("REQ-1", head: new string('0', 40)), Here("REQ-1", passed: false) };

        var row = Rows(ProjectCoverage.Compute(_request, Brief(), entries))["REQ-1"];
        var withoutFailure = Rows(ProjectCoverage.Compute(_request, Brief(), entries[..3]))["REQ-1"];

        Assert.Equal("PROOF-FAILED", row.ReasonCode);
        Assert.Equal("PROOF-STALE-HEAD", withoutFailure.ReasonCode);
    }

    [Fact]
    public void A_brief_behind_the_approved_source_makes_every_requirement_stale()
    {
        var proof = ProjectCoverage.Compute(_request, Brief(approved: _amended), [Here("REQ-1"), Here("REQ-2"), Here("REQ-3")]);

        Assert.All(proof.Requirements, static r => Assert.Equal((RequirementState.Stale, "SCOPE-DRIFT"), (r.State, r.ReasonCode)));
    }

    [Fact]
    public void One_proved_one_deferred_one_absent_lands_one_in_each_bucket()
    {
        var proof = ProjectCoverage.Compute(_request, Brief(deferral: new("human:owner", "Waits for the sync rework.")), [Here("REQ-1")]);

        Assert.Equal(
            [RequirementState.Verified, RequirementState.Deferred, RequirementState.Missing],
            proof.Requirements.Select(static r => r.State));
        Assert.Equal("PROOF-DEFERRED", Rows(proof)["REQ-2"].ReasonCode);
    }

    [Theory]
    [InlineData("session:launch:abc")]
    [InlineData("human:")]
    [InlineData("")]
    public void A_deferral_no_person_approved_is_missing(string approver)
    {
        var row = Rows(ProjectCoverage.Compute(_request, Brief(deferral: new(approver, "later")), []))["REQ-2"];

        Assert.Equal((RequirementState.Missing, "PROOF-DEFERRAL-UNAPPROVED"), (row.State, row.ReasonCode));
    }

    [Fact]
    public void Every_reason_code_is_upper_case_letters_and_dashes()
    {
        var proof = ProjectCoverage.Compute(_request, Brief(deferral: new("bot", "x")), [Here("REQ-1", head: new string('0', 40)), Sibling("REQ-3", ProofOrigin.AssignedSibling)]);

        Assert.All(proof.Requirements.Select(static r => r.ReasonCode).OfType<string>(), static code => Assert.Matches("^[A-Z-]+$", code));
    }

    [Fact]
    public async Task The_reader_returns_the_briefs_digests_and_passes_a_source_error_through()
    {
        var ok = await new ProjectProofReader(new Briefs(Brief()), new Proofs([Here("REQ-1")])).Read(_request, TestContext.Current.CancellationToken);
        var noBrief = await new ProjectProofReader(new Briefs(SindriErrors.ReadyProofUnavailable.With("no frozen brief")), new Proofs([])).Read(_request, TestContext.Current.CancellationToken);
        var noProof = await new ProjectProofReader(new Briefs(Brief()), new Proofs(SindriErrors.ReadyProofUnavailable.With("proof unreadable"))).Read(_request, TestContext.Current.CancellationToken);

        Assert.Equal((_scope, _amendments, 3), (ok.Value.ScopeDigest, ok.Value.AmendmentDigest, ok.Value.Requirements.Count));
        Assert.Equal("SND-READY-002", noBrief.Error.Code);
        Assert.Equal("SND-READY-002", noProof.Error.Code);
    }

    private sealed class Briefs(Result<ProjectBrief> brief) : IProjectBriefSource
    {
        public ValueTask<Result<ProjectBrief>> Read(ProjectProofRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(brief);
    }

    private sealed class Proofs(Result<IReadOnlyList<ProofEntry>> entries) : IProjectProofSource
    {
        public Proofs(ProofEntry[] entries)
            : this(Results.Success<IReadOnlyList<ProofEntry>>(entries))
        {
        }

        public ValueTask<Result<IReadOnlyList<ProofEntry>>> Read(ProjectProofRequest request, CancellationToken cancellationToken) => ValueTask.FromResult(entries);
    }
}
