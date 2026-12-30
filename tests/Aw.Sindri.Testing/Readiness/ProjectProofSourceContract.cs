using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;
using Xunit;

namespace Aw.Sindri.Testing.Readiness;

/// <summary>What every <see cref="IProjectProofSource"/> honours: missing pulls return SND-READY-002, seeded entries round-trip every field, and pulls stay isolated.</summary>
public abstract class ProjectProofSourceContract
{
    private static readonly ProjectProofRequest _request = new(4242, 7, new string('b', 40), new string('c', 40), new string('a', 40), "sha256:" + new string('d', 64));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates the source.</summary>
    /// <returns>The source.</returns>
    protected abstract IProjectProofSource Create();

    /// <summary>Seeds proof entries into the backing store for one pull request.</summary>
    /// <param name="repoId">Repository id.</param>
    /// <param name="number">Pull request number.</param>
    /// <param name="entries">Proof entries.</param>
    /// <param name="cancellationToken">Cancels the seed.</param>
    /// <returns>A task that completes when seeded.</returns>
    protected abstract Task Seed(long repoId, int number, IReadOnlyList<ProofEntry> entries, CancellationToken cancellationToken);

    [Fact]
    public async Task A_missing_proof_returns_SND_READY_002()
    {
        var result = await Create().Read(_request, Token);

        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, result.Error.Code);
    }

    [Fact]
    public async Task Seeded_entries_round_trip_and_other_pulls_stay_isolated()
    {
        ProofEntry[] entries =
        [
            new("REQ-1", ProofOrigin.ThisPull, "acme/widgets#7", _request.Head, _request.MergeBase, "sha256:scope", ["sha256:art-1"], Readable: true, Passed: true),
            new("REQ-2", ProofOrigin.AssignedSibling, "acme/widgets#8", new string('f', 40), new string('9', 40), "sha256:scope", [], Readable: true, Passed: false),
        ];
        await Seed(4242, 7, entries, Token);
        var source = Create();

        var found = await source.Read(_request, Token);
        var otherPr = await source.Read(_request with { Number = 8 }, Token);
        var otherRepo = await source.Read(_request with { RepoId = 9999 }, Token);

        Expect.True(found.IsSuccess);
        Expect.Equal(2, found.Value.Count);
        Expect.Equal(("REQ-1", ProofOrigin.ThisPull, true, true), (found.Value[0].Requirement, found.Value[0].Origin, found.Value[0].Readable, found.Value[0].Passed));
        Expect.True(found.Value[0].ArtifactDigests.SequenceEqual(["sha256:art-1"], StringComparer.Ordinal));
        Expect.Equal(("REQ-2", ProofOrigin.AssignedSibling, 0), (found.Value[1].Requirement, found.Value[1].Origin, found.Value[1].ArtifactDigests.Count));
        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, otherPr.Error.Code);
        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, otherRepo.Error.Code);
    }
}
