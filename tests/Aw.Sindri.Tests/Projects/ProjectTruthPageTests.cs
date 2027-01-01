using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Projects.Cards;
using Aw.Sindri.Core.Projects.Sources;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Projects.Vocabulary;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ProjectFacts;

namespace Aw.Sindri.Tests.Projects;

/// <summary>The page's truth (issue 3718): the facts are read once per page, for every card together, never once per project.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectTruthPageTests
{
    private static readonly string[] _repos = ["acme/api", "acme/infra", "acme/web"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ProjectCard Card(string key, params string[] links) =>
        new(key, ProjectOrigin.HandMade, key, Description: null, ProjectState.InProgress, StateSetByOwner: false, Health: null, Lead: null, Target: null, OpenIssues: null, Counting: false,
            OpenPrs: null, PrScope: null, LastActivity: null, FinishedAt: null, [], [.. links.Select(static l => new ProjectLink(l, l))], Notes: null, Synced: true, Version: 1);

    private sealed class CountingFacts : IProjectTruthFacts
    {
        internal List<ProjectSources> Asked { get; } = [];

        public ValueTask<Result<ProjectTruthFacts>> Read(ProjectSources union, CancellationToken cancellationToken)
        {
            Asked.Add(union);
            ReviewPull pull = new("acme/api", 1, "PR 1", "sam", Draft: false, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
                "abc", [], [], ReviewersRead: true, [], "https://github.com/acme/api/pull/1", Mergeable: false);
            Result<ProjectTruthFacts> facts = new ProjectTruthFacts([pull], new Dictionary<string, ReviewSummary>(StringComparer.Ordinal), [], [], Owner: null);
            return ValueTask.FromResult(facts);
        }
    }

    [Fact]
    public async Task Linear_projects_sharing_a_repo_do_not_inherit_each_others_blocked_pulls()
    {
        var first = Card("linear:project/a") with { LinearPullUrls = ["https://github.com/acme/api/pull/1"], Origin = ProjectOrigin.Led, Repos = ["acme/api"] };
        var second = Card("prj_b") with { Origin = ProjectOrigin.Attached, Repos = ["acme/api"], OpenPrs = 0 };
        var page = new ProjectsPage(Empty: null, Viewer: null, [], [first, second], [], []);

        var result = await ProjectTruthPage.Attach(page, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), new CountingFacts(), Token);

        Assert.Equal(1, result.Projects[0].Truth.Health?.Blocked);
        Assert.Empty(result.Projects[1].Truth.OpenPrs);
        Assert.Null(result.Projects[1].Truth.Health);
    }

    [Fact]
    public async Task A_page_of_three_projects_reads_the_facts_once_for_the_union_of_their_sources()
    {
        var page = new ProjectsPage(Empty: null, Viewer: null, [], [Card("prj_a", "https://github.com/acme/api"), Card("prj_b", "https://github.com/acme/web"), Card("prj_c")], [], []);
        var facts = new CountingFacts();
        IReadOnlyDictionary<string, IReadOnlyList<string>> profile = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["prj_c"] = ["acme/infra"] };

        var attached = await ProjectTruthPage.Attach(page, profile, facts, Token);

        var asked = Assert.Single(facts.Asked);
        Assert.Equal(_repos, asked.Repos.Order(StringComparer.Ordinal).ToArray());
        _ = Assert.Single(attached.Projects.Single(static c => c.Key == "prj_a").Truth.OpenPrs);
        Assert.Empty(attached.Projects.Single(static c => c.Key == "prj_b").Truth.OpenPrs);
    }

    [Fact]
    public async Task A_repo_that_only_a_branch_source_names_is_in_the_facts_read()
    {
        var card = Card("prj_a") with { Branches = [new BranchSource("acme/web", "feat/", IsPrefix: true)] };
        var page = new ProjectsPage(Empty: null, Viewer: null, [], [card], [], []);
        var facts = new CountingFacts();

        _ = await ProjectTruthPage.Attach(page, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), facts, Token);

        Assert.Equal(["acme/web"], Assert.Single(facts.Asked).Repos);
    }
}
