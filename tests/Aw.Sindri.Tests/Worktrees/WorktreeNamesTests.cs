using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The pure branch and folder rules of the worktree manager (D13): a branch that git or a shell could read as an option or a path never gets near a command line.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreeNamesTests
{
    [Theory]
    [InlineData("-b")]
    [InlineData("--detach")]
    [InlineData("../x")]
    [InlineData("a..b")]
    [InlineData("a b")]
    [InlineData("a@{1}")]
    [InlineData("a//b")]
    [InlineData("/abs")]
    [InlineData("trail/")]
    [InlineData("x.lock")]
    [InlineData("a:b")]
    [InlineData("a~1")]
    [InlineData("")]
    public void A_branch_that_could_be_an_option_or_a_path_is_refused(string branch) =>
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, WorktreeNames.CheckBranch(branch)?.Code);

    [Theory]
    [InlineData("origin/main")]
    [InlineData("origin/feat/x")]
    [InlineData("Origin/main")]
    [InlineData("refs/heads/x")]
    [InlineData("heads/main")]
    [InlineData("remotes/origin/main")]
    [InlineData("tags/v1")]
    [InlineData("HEAD")]
    [InlineData("head")]
    [InlineData("@")]
    public void A_branch_that_git_could_read_as_another_ref_is_refused(string branch) =>
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, WorktreeNames.CheckBranch(branch)?.Code);

    [Theory]
    [InlineData("feat/login")]
    [InlineData("fix-12_a.b")]
    [InlineData("boards/worktree")]
    [InlineData("original/x")]
    [InlineData("feat/origin/main")]
    [InlineData("headless")]
    [InlineData("a@b")]
    public void A_plain_branch_passes(string branch) => Assert.Null(WorktreeNames.CheckBranch(branch));

    [Theory]
    [InlineData("-b")]
    [InlineData("--detach")]
    [InlineData("--orphan=x")]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("main\n--force")]
    [InlineData("main..feat")]
    [InlineData("main@{1}")]
    [InlineData("HEAD:README.md")]
    public void A_base_that_could_be_an_option_or_is_not_one_commit_is_refused(string reference) =>
        Assert.Equal(SindriErrors.WorktreeInvalid.Code, WorktreeNames.CheckBase(reference)?.Code);

    [Theory]
    [InlineData("HEAD")]
    [InlineData("head")]
    [InlineData("HEAD~2")]
    [InlineData("HEAD^")]
    [InlineData("Head^2~1")]
    [InlineData("HEAD^{commit}")]
    [InlineData("HEAD@{1}")]
    [InlineData("@")]
    [InlineData("@~2")]
    [InlineData("@^")]
    [InlineData("@{1}")]
    [InlineData("@{u}")]
    [InlineData("ORIG_HEAD")]
    [InlineData("orig_head~1")]
    [InlineData("FETCH_HEAD")]
    [InlineData("MERGE_HEAD")]
    [InlineData("CHERRY_PICK_HEAD")]
    [InlineData("REVERT_HEAD")]
    [InlineData("REBASE_HEAD")]
    [InlineData("BISECT_HEAD")]
    public void A_base_each_worktree_has_its_own_of_is_refused_and_the_message_says_to_pass_a_sha(string reference)
    {
        var refused = WorktreeNames.CheckBase(reference);

        Assert.Equal(SindriErrors.WorktreeInvalid.Code, refused?.Code);
        Assert.Contains("--base \"$(git rev-parse HEAD)\"", refused?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_base_over_200_characters_is_refused() => Assert.Equal(SindriErrors.WorktreeInvalid.Code, WorktreeNames.CheckBase(new string('a', 201))?.Code);

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef01234567")]
    [InlineData("0123abc")]
    [InlineData("main")]
    [InlineData("feat/login")]
    [InlineData("origin/feat/login")]
    [InlineData("refs/remotes/origin/main")]
    [InlineData("v1.2.0")]
    [InlineData("main~2")]
    [InlineData("v1.2.0^{commit}")]
    [InlineData("origin/HEAD")]
    [InlineData("feature/head")]
    [InlineData("HEAD-fix")]
    [InlineData("headless")]
    [InlineData("a@b")]
    public void A_commit_a_branch_a_remote_branch_and_a_tag_pass_as_a_base(string reference) => Assert.Null(WorktreeNames.CheckBase(reference));

    [Theory]
    [InlineData("feat/Login Page", null, "feat-login-page")]
    [InlineData("a/b", "ENG-12", "eng-12-a-b")]
    [InlineData("---", null, "worktree")]
    [InlineData("é/x", null, "x")]
    public void The_folder_name_holds_only_safe_characters(string branch, string? issue, string expected) =>
        Assert.Equal(expected, WorktreeNames.Slug(branch, issue));

    [Fact]
    public void The_folder_name_never_starts_with_a_dot_or_a_dash_and_is_one_path_segment()
    {
        var slug = WorktreeNames.Slug("../../etc/passwd");

        Assert.DoesNotContain('/', slug);
        Assert.False(slug.StartsWith('.') || slug.StartsWith('-'));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("ENG-12")]
    public void Two_names_that_differ_past_the_cut_get_two_folders(string? issue)
    {
        var first = WorktreeNames.Slug(new string('a', 120) + "-one", issue);
        var second = WorktreeNames.Slug(new string('a', 120) + "-two", issue);

        Assert.NotEqual(first, second, StringComparer.Ordinal);
        Assert.Equal(100, first.Length);
        Assert.Equal(first, WorktreeNames.Slug(new string('a', 120) + "-one", issue));
    }

    [Fact]
    public void A_name_of_100_characters_is_not_cut() => Assert.Equal(new string('a', 100), WorktreeNames.Slug(new string('a', 100)));

    [Theory]
    [InlineData("/home/me/aw-wt/x", true)]
    [InlineData("../x", true)]
    [InlineData("wt_0123456789ab", false)]
    [InlineData("wt_01/23", true)]
    [InlineData("0123456789ab", true)]
    public void A_release_takes_an_id_and_never_a_path(string text, bool isPath) => Assert.Equal(isPath, WorktreeNames.LooksLikePath(text));
}
