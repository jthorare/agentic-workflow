using Aw.Context.Core.Engine;
using Aw.Context.Core.Trust;
using Aw.Context.Infrastructure.Docs;
using Aw.Context.Infrastructure.Git;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Records;
using Aw.Context.Tests.Infrastructure;

namespace Aw.Context.Tests.Sync;

/// <summary>A repo's living docs (control plane hardening PR 6): git-tracked files its living globs match join the repo-docs pass beside the default doc globs, once per path, never past the deny globs.</summary>
[Trait("Lane", "integration")]
public sealed class RepoDocsFeedLivingDocsTests : IDisposable
{
    private static readonly string[] _globs = ["docs/**/*.md"];
    private static readonly string[] _living = ["infra/projects/**/*.md"];

    private readonly FakeRecordStore _store = new();
    private readonly Scrubbers _scrubbers = new FakeScrubberFactory().For([]).Value;
    private readonly TempGitRepo _git = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["docs/a.md"] = "# Alpha\n\nThe alpha doc.\n",
        ["infra/projects/net/arch.md"] = "# Network\n\nThe network architecture.\n",
        ["infra/projects/net/secret/keys.md"] = "# Keys\n\nDenied.\n",
        ["infra/projects/net/notes.txt"] = "not markdown",
        ["other/z.md"] = "# Zed\n\nNot a living doc.\n",
    });

    public void Dispose() => _git.Dispose();

    private RepoDocsFeed Feed(ContextRepo repo) => new([repo], _globs, [], _store, new GitCli(), _scrubbers);

    [Fact]
    public async Task ContextLibraryDocFacts_IndexesLivingDocsMatchingInfraProjectsGlob()
    {
        var repo = _git.Repo with { LivingDocs = _living, DenyPaths = [.. PathDenylist.Defaults, "infra/projects/net/secret/**"] };

        var run = await FeedRun.Once(Feed(repo), _store, _scrubbers);

        Assert.Equal(
            ["repo:aw-split-panes/docs/a.md", "repo:aw-split-panes/infra/projects/net/arch.md"],
            run.Page.Items.Select(i => i.Key.Value).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_path_both_the_doc_globs_and_the_living_globs_match_is_one_record()
    {
        var repo = _git.Repo with { LivingDocs = ["docs/**/*.md", "**/a.md"] };

        var run = await FeedRun.Once(Feed(repo), _store, _scrubbers);

        Assert.Equal(["repo:aw-split-panes/docs/a.md"], run.Page.Items.Select(i => i.Key.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Without_living_globs_the_repo_indexes_what_it_did_before()
    {
        var run = await FeedRun.Once(Feed(_git.Repo), _store, _scrubbers);

        Assert.Equal(["repo:aw-split-panes/docs/a.md"], run.Page.Items.Select(i => i.Key.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Turning_the_living_globs_on_pulls_again_at_the_same_head_and_turning_them_off_removes_the_docs()
    {
        _ = await FeedRun.Once(Feed(_git.Repo), _store, _scrubbers);

        var on = await FeedRun.Once(Feed(_git.Repo with { LivingDocs = _living }), _store, _scrubbers);
        var off = await FeedRun.Once(Feed(_git.Repo), _store, _scrubbers);

        Assert.Contains("repo:aw-split-panes/infra/projects/net/arch.md", on.Page.Items.Select(i => i.Key.Value), StringComparer.Ordinal);
        Assert.Contains("repo:aw-split-panes/infra/projects/net/arch.md", off.Page.Removed.Select(k => k.Value), StringComparer.Ordinal);
    }
}
