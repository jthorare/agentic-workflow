using Aw.Sindri.Core.CardContracts;
using Xunit;

namespace Aw.Sindri.Testing.Boards;

/// <summary>
/// The contract every <see cref="IOpenPrIndex"/> honours (issue 5250): returns only requested PRs that have stored closed/merged records (normalized to lower-case repo), omits unknown/open PRs, and returns null when the source cannot be trusted.
/// </summary>
public abstract class OpenPrIndexContract
{
    /// <summary>The repository slug used by contract test cases.</summary>
    protected const string Repo = "acme/api";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a trusted index seeded with closed/merged PRs.</summary>
    /// <param name="closed">Closed/merged PRs to store.</param>
    /// <returns>The index.</returns>
    protected abstract Task<IOpenPrIndex> Trusted(params (string Pr, bool Merged)[] closed);

    /// <summary>Creates a trusted index seeded with closed/merged PRs and head commit shas.</summary>
    /// <param name="closed">Closed/merged PRs with their head commit facts.</param>
    /// <returns>The index.</returns>
    protected abstract Task<IOpenPrIndex> TrustedPulls(params (string Pr, ClosedPull Pull)[] closed);

    /// <summary>Creates an untrusted index (no full sync or last pull failed).</summary>
    /// <param name="closed">Closed/merged PRs that would otherwise be stored.</param>
    /// <returns>The index.</returns>
    protected abstract Task<IOpenPrIndex> Untrusted(params (string Pr, bool Merged)[] closed);

    /// <summary>Only requested closed/merged PRs are returned; unrequested and unknown PRs are omitted, and repo casing is normalized to lower case.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Closed_returns_only_requested_closed_and_merged_prs_with_lower_case_repo_keys()
    {
        var index = await Trusted((Repo + "#7", false), (Repo + "#8", true), (Repo + "#9", true));

        var result = await index.Closed(["Acme/API#7", Repo + "#8", Repo + "#99"], Token);

        Expect.True(result.IsSuccess);
        var map = result.Value;
        Expect.True(map is not null);
        Expect.Equal(2, map!.Count);
        Expect.True(!map[Repo + "#7"].Merged);
        Expect.True(map[Repo + "#8"].Merged);
        Expect.True(!map.ContainsKey(Repo + "#9"));
        Expect.True(!map.ContainsKey(Repo + "#99"));
    }

    /// <summary>A merged PR preserves its stored head commit sha, while an unmerged closed PR always reports a null head sha.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Closed_returns_head_sha_only_for_merged_prs()
    {
        var mergedSha = new string('a', 40);
        var closedSha = new string('b', 40);
        var index = await TrustedPulls(
            (Repo + "#10", new ClosedPull(Merged: true, mergedSha)),
            (Repo + "#11", new ClosedPull(Merged: false, closedSha)),
            (Repo + "#12", new ClosedPull(Merged: true, HeadSha: null)));

        var result = await index.Closed([Repo + "#10", Repo + "#11", Repo + "#12"], Token);

        Expect.True(result.IsSuccess);
        var map = result.Value!;
        Expect.Equal(mergedSha, map[Repo + "#10"].HeadSha);
        Expect.True(map[Repo + "#11"].HeadSha is null);
        Expect.True(map[Repo + "#12"].HeadSha is null);
    }

    /// <summary>An empty request against a trusted source returns an empty map; against an untrusted source it returns null.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_untrusted_source_answers_null_and_an_empty_trusted_request_answers_empty()
    {
        var trusted = await Trusted((Repo + "#7", true));
        var untrusted = await Untrusted((Repo + "#7", true));

        var empty = await trusted.Closed([], Token);
        var none = await untrusted.Closed([Repo + "#7"], Token);

        Expect.True(empty.IsSuccess);
        Expect.True(empty.Value is { Count: 0 });
        Expect.True(none.IsSuccess);
        Expect.True(none.Value is null);
    }
}
