using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Connectors.Features;
using Aw.Connectors.Testing;
using Aw.Connectors.Testing.GitHub;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Connectors.Tests.GitHub;

/// <summary>#4520: the connector reads named pull requests again whatever their change time, one pull request read each.</summary>
public sealed class GitHubConnectorRereadTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IPullRereader Connector(FakeGitHubReader reader, params string[] repos)
    {
        var provider = new ServiceCollection().AddSingleton<TimeProvider>(new FakeTimeProvider(_now)).AddSingleton<IGitHubReader>(reader).AddConnectorsFeatures().BuildServiceProvider();
        var settings = GitHubSettings.Create(repos, token: null, host: null, allowPrivateHost: false, commentCap: null).Value;
        return Assert.IsType<IPullRereader>(provider.GetRequiredService<IGitHubConnectorFactory>().Create(settings, reader, TimeSpan.FromDays(30)), exactMatch: false);
    }

    private static FakeGitHubReader WithPull(bool? mergeable, string? headRef) =>
        new FakeGitHubReader()
            .Add("acme/widgets", A.GitHubIssue(12).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .AddPull("acme/widgets", 12, new GitHubPullDetail(Merged: false, Draft: false, MergedAt: null, [], HeadSha: "abc", Mergeable: mergeable, HeadRef: headRef));

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_read_again_carries_what_GitHub_says_now_with_one_pull_read_and_no_list_read()
    {
        var reader = WithPull(mergeable: false, headRef: "feat/x");

        var page = await Connector(reader, "acme/widgets").Reread(["github:pr/acme/widgets/12"], Ct);

        var item = Assert.Single(page.Items);
        Assert.Equal("github:pr/acme/widgets/12", item.Key);
        Assert.Equal((false, "feat/x"), (item.Pull!.Mergeable, item.Pull.HeadRef));
        Assert.Empty(reader.Calls);
        _ = Assert.Single(reader.Reads, static r => r.StartsWith("pull ", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_whose_head_is_the_known_one_comes_back_without_path_links_and_a_new_head_has_them()
    {
        var reader = new FakeGitHubReader()
            .Add("acme/widgets", A.GitHubIssue(12).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .AddPull("acme/widgets", 12, new GitHubPullDetail(Merged: false, Draft: false, MergedAt: null, ["src/a.cs"], HeadSha: "abc", Mergeable: true, HeadRef: "feat/x"));
        var connector = Connector(reader, "acme/widgets");
        var keys = new[] { "github:pr/acme/widgets/12" };

        var same = Assert.Single((await connector.Reread(keys, new Dictionary<string, string>(StringComparer.Ordinal) { [keys[0]] = "abc" }, Ct)).Items);
        var moved = Assert.Single((await connector.Reread(keys, new Dictionary<string, string>(StringComparer.Ordinal) { [keys[0]] = "old" }, Ct)).Items);

        Assert.DoesNotContain(same.Links, static l => l.Key.StartsWith("path:", StringComparison.Ordinal));
        Assert.Contains(moved.Links, static l => l.Key.StartsWith("path:", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_key_of_a_repo_the_profile_does_not_list_and_a_key_that_is_not_a_pull_request_are_skipped_without_a_read()
    {
        var reader = WithPull(mergeable: true, headRef: "main-fix");

        var page = await Connector(reader, "acme/widgets").Reread(["github:pr/other/repo/12", "github:issue/acme/widgets/12", "github:pr/acme/widgets/notanumber"], Ct);

        Assert.Empty(page.Items);
        Assert.Empty(reader.Reads);
        Assert.Equal(3, page.Asked);   // gone through, so the caller moves their sync time
        Assert.Null(page.Failed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_read_again_is_the_same_record_a_list_pull_makes_with_its_comments_and_reviews()
    {
        var reader = new FakeGitHubReader()
            .Add("acme/widgets", A.GitHubIssue(12).UpdatedAt(_now.AddDays(-2)).AsPullRequest().WithComments(1))
            .AddComment("acme/widgets", A.GitHubComment(500).On(12).WithBody("Looks right.").By("bob").UpdatedAt(_now.AddDays(-2)))
            .AddPull("acme/widgets", 12, new GitHubPullDetail(Merged: false, Draft: false, MergedAt: null, ["src/a.cs"], HeadSha: "abc", Mergeable: true, HeadRef: "feat/x"))
            .AddReviews("acme/widgets", 12, new ConnectorReview("bob", "abc", NewCommits: 0, State: "APPROVED"));
        var connector = Connector(reader, "acme/widgets");
        var pulled = Assert.Single((await ((IConnector)connector).Pull(after: null, 10, before: null, Ct)).Value.Items);

        var again = Assert.Single((await connector.Reread(["github:pr/acme/widgets/12"], Ct)).Items);

        Assert.Equal((pulled.Text, pulled.Version, pulled.State), (again.Text, again.Version, again.State));
        Assert.Equal(pulled.Links, again.Links);
        Assert.Equal(pulled.Pull!.Reviews, again.Pull!.Reviews);
        Assert.Contains("Looks right.", again.Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_failed_read_with_nothing_read_yet_is_the_error()
    {
        var reader = WithPull(mergeable: null, headRef: null).Fail(new Kernel.Error("AW-CONNECTORS-009", Kernel.ErrorKind.Unavailable, "rate limited"));

        var read = await Connector(reader, "acme/widgets").Reread(["github:pr/acme/widgets/12"], Ct);

        Assert.Empty(read.Items);
        Assert.Equal("AW-CONNECTORS-009", read.Failed?.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_whose_read_fails_in_the_middle_does_not_stop_the_ones_after_it_and_its_error_is_reported()
    {
        var reader = WithPull(mergeable: null, headRef: null)
            .Add("acme/widgets", A.GitHubIssue(11).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .Add("acme/widgets", A.GitHubIssue(13).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .FailPull("acme/widgets", 12, new Kernel.Error("AW-CONNECTORS-005", Kernel.ErrorKind.Unavailable, "GitHub answered 502"));

        var read = await Connector(reader, "acme/widgets").Reread(["github:pr/acme/widgets/11", "github:pr/acme/widgets/12", "github:pr/acme/widgets/13"], Ct);

        Assert.Equal(["github:pr/acme/widgets/11", "github:pr/acme/widgets/13"], read.Items.Select(static i => i.Key), StringComparer.Ordinal);
        Assert.Equal("AW-CONNECTORS-005", read.Failed?.Code);
        Assert.Equal(3, read.Asked);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_rate_limit_stops_the_read_and_the_keys_from_it_on_are_not_counted_as_asked()
    {
        var reader = WithPull(mergeable: null, headRef: null)
            .Add("acme/widgets", A.GitHubIssue(11).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .Add("acme/widgets", A.GitHubIssue(13).UpdatedAt(_now.AddDays(-9)).AsPullRequest())
            .FailPull("acme/widgets", 12, new Kernel.Error("AW-CONNECTORS-009", Kernel.ErrorKind.RateLimited, "rate limited"));

        var read = await Connector(reader, "acme/widgets").Reread(["github:pr/acme/widgets/11", "github:pr/acme/widgets/12", "github:pr/acme/widgets/13"], Ct);

        Assert.Equal("github:pr/acme/widgets/11", Assert.Single(read.Items).Key);
        Assert.Equal("AW-CONNECTORS-009", read.Failed?.Code);
        Assert.Equal(1, read.Asked);
        Assert.DoesNotContain("pull acme/widgets#13", reader.Reads, StringComparer.Ordinal);
    }
}
