using Aw.Sindri.Core;
using Aw.Sindri.Core.Reviews.Readiness;
using Xunit;

namespace Aw.Sindri.Testing.Readiness;

/// <summary>What every <see cref="IProjectBriefSource"/> honours: missing pulls return SND-READY-002, seeded briefs round-trip every field, and pulls stay isolated.</summary>
public abstract class ProjectBriefSourceContract
{
    private static readonly ProjectProofRequest _request = new(4242, 7, new string('b', 40), new string('c', 40), new string('a', 40), "sha256:" + new string('d', 64));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates the source.</summary>
    /// <returns>The source.</returns>
    protected abstract IProjectBriefSource Create();

    /// <summary>Seeds a brief into the backing store for one pull request.</summary>
    /// <param name="repoId">Repository id.</param>
    /// <param name="number">Pull request number.</param>
    /// <param name="brief">Frozen brief.</param>
    /// <param name="cancellationToken">Cancels the seed.</param>
    /// <returns>A task that completes when seeded.</returns>
    protected abstract Task Seed(long repoId, int number, ProjectBrief brief, CancellationToken cancellationToken);

    [Fact]
    public async Task A_missing_brief_returns_SND_READY_002()
    {
        var result = await Create().Read(_request, Token);

        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_seeded_brief_round_trips_and_other_pulls_stay_isolated()
    {
        var brief = new ProjectBrief("sha256:scope", "sha256:amend", "sha256:scope", [new("REQ-1", "src/app.cs"), new("REQ-2", "src/other.cs", new("human:owner", "later"))]);
        await Seed(4242, 7, brief, Token);
        var source = Create();

        var found = await source.Read(_request, Token);
        var otherPr = await source.Read(_request with { Number = 8 }, Token);
        var otherRepo = await source.Read(_request with { RepoId = 9999 }, Token);

        Expect.True(found.IsSuccess);
        Expect.Equal((brief.ScopeDigest, brief.AmendmentDigest, brief.ApprovedSourceDigest), (found.Value.ScopeDigest, found.Value.AmendmentDigest, found.Value.ApprovedSourceDigest));
        Expect.Equal(2, found.Value.Requirements.Count);
        Expect.Equal(brief.Requirements[1], found.Value.Requirements[1]);
        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, otherPr.Error.Code);
        Expect.Equal(SindriErrors.ReadyProofUnavailable.Code, otherRepo.Error.Code);
    }
}
