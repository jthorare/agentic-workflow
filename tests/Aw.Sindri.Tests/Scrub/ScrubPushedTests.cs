using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>
/// 'sindri scrub --pushed' (issue 5377) against a real throwaway repo: every commit the remote does not have is scanned on its own, a merge only for its own lines, and a commit that can't be read is
/// refused. 'The remote has it' is a remote-tracking ref set by hand.
/// </summary>
public sealed class ScrubPushedTests
{
    private const string Zeros = "0000000000000000000000000000000000000000";

    private static readonly string _secretLine = $"k = \"{ScrubFixtures.Secret}\"\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_in_the_only_new_commit_is_refused_with_the_commit_the_file_and_the_line()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", "plain\n" + _secretLine);

        var done = await Scan(repo, $"{sha}:{Zeros}");

        AssertRefused(done, $"{sha[..12]} f.txt:2");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_in_a_root_commit_is_refused()
    {
        using var repo = await TempGitRepo.Create(commits: 0);
        var sha = await Commit(repo, "f.txt", _secretLine);

        var done = await Scan(repo, sha);

        AssertRefused(done, $"{sha[..12]} f.txt:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_that_a_later_commit_removes_is_still_refused_and_names_the_commit_that_added_it()
    {
        using var repo = await Pushed();
        var added = await Commit(repo, "f.txt", _secretLine);
        var head = await Commit(repo, "f.txt", "clean\n");

        var done = await Scan(repo, $"{head}:{Zeros}");

        AssertRefused(done, $"{added[..12]} f.txt:1");
        Assert.DoesNotContain(head[..12], done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_only_the_merge_commit_adds_is_refused()
    {
        using var repo = await Pushed();
        await Merge(repo, sideText: "side\n", mergeText: _secretLine);
        var head = await repo.Git("rev-parse", "HEAD");

        var done = await Scan(repo, $"{head}:{Zeros}");

        AssertRefused(done, $"{head[..12]} merge.txt:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_merge_is_not_refused_for_a_line_one_of_its_parents_already_has()
    {
        using var repo = await Pushed();
        await Merge(repo, sideText: _secretLine, mergeText: "clean\n");   // both parents are on the remote

        var done = await Scan(repo, $"{await repo.Git("rev-parse", "HEAD")}:{Zeros}");

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_only_in_commits_the_remote_already_has_passes()
    {
        using var repo = await Pushed();
        _ = await Commit(repo, "f.txt", _secretLine);
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        var head = await Commit(repo, "g.txt", "clean\n");

        var done = await Scan(repo, $"{head}:{Zeros}");

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_commits_the_remote_sha_reaches_are_not_scanned_again_without_a_tracking_ref()
    {
        using var repo = await Pushed();
        var old = await Commit(repo, "f.txt", _secretLine);
        var head = await Commit(repo, "g.txt", "clean\n");

        var done = await Scan(repo, $"{head}:{old}");

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_remote_sha_this_repo_does_not_have_hides_no_commit()
    {
        using var repo = await Pushed();
        var head = await Commit(repo, "f.txt", _secretLine);

        var done = await Scan(repo, $"{head}:{new string('a', 40)}");

        AssertRefused(done, $"{head[..12]} f.txt:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Every_pushed_ref_is_scanned_and_a_commit_two_refs_share_is_named_once()
    {
        using var repo = await Pushed();
        var clean = await repo.Git("rev-parse", "HEAD");
        var bad = await Commit(repo, "f.txt", _secretLine);
        var head = await Commit(repo, "g.txt", "clean\n");

        var done = await Scan(repo, clean, $"{bad}:{Zeros}", $"{head}:{Zeros}");

        AssertRefused(done, $"{bad[..12]} f.txt:1");
        Assert.Contains("1 likely secret(s)", done.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_replace_ref_does_not_hide_the_commit_that_is_really_sent()
    {
        using var repo = await Pushed();
        var baseSha = await repo.Git("rev-parse", "HEAD");
        var bad = await Commit(repo, "f.txt", _secretLine);
        _ = await repo.Git("checkout", "-q", "--detach", baseSha);
        var clean = await Commit(repo, "f.txt", "clean\n");
        _ = await repo.Git("replace", bad, clean);

        var done = await Scan(repo, $"{bad}:{Zeros}");

        AssertRefused(done, $"{bad[..12]} f.txt:1");
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_secret_in_the_file_name_is_not_repeated_in_the_refusal()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, ScrubFixtures.Secret + ".txt", _secretLine);

        var done = await Scan(repo, $"{sha}:{Zeros}");

        AssertRefused(done, sha[..12]);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_refusal_says_to_rewrite_the_history_and_to_rotate_the_secret()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", _secretLine);

        var done = await Scan(repo, $"{sha}:{Zeros}");

        AssertRefused(done, "rotate");
        Assert.Contains("history", done.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("1234567890123456789012345678901234567890")]   // well formed, but no such commit
    [InlineData("HEAD")]
    [InlineData("--all")]
    [InlineData("")]
    public async Task A_commit_that_cannot_be_read_is_SND_SCRUB_008(string pushed)
    {
        using var repo = await Pushed();

        var done = await Scan(repo, pushed);

        Assert.True(done.IsError, "an unreadable commit passed the scan");
        Assert.Equal("SND-SCRUB-008", done.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_remote_side_that_is_a_name_and_not_an_id_is_SND_SCRUB_008_even_for_a_clean_commit()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", "plain\n");

        var done = await Scan(repo, sha + ":main");

        Assert.True(done.IsError, "a name where git gives an id passed the scan");
        Assert.Equal("SND-SCRUB-008", done.Error.Code);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_commit_whose_file_content_is_gone_is_SND_SCRUB_008()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", "plain\n");
        var blob = await repo.Git("rev-parse", "HEAD:f.txt");
        File.Delete(Path.Combine(repo.Path, ".git", "objects", blob[..2], blob[2..]));

        var done = await Scan(repo, $"{sha}:{Zeros}");

        Assert.True(done.IsError, "a commit with an unreadable diff passed the scan");
        Assert.Equal("SND-SCRUB-008", done.Error.Code);
        Assert.Contains(sha[..12], done.Error.Message, StringComparison.Ordinal);
    }

    private static async Task<Result<ScrubResponse>> Scan(TempGitRepo repo, params string[] pushed) =>
        await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Pushed, Repo: repo.Path, Pushed: pushed), Token);

    private static void AssertRefused(Result<ScrubResponse> done, string where)
    {
        Assert.True(done.IsError, "the pushed secret passed the scan");
        Assert.Equal("SND-SCRUB-007", done.Error.Code);
        Assert.Contains(where, done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Error.Message, StringComparison.Ordinal);
    }

    // A repo whose one commit the remote has.
    private static async Task<TempGitRepo> Pushed()
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        return repo;
    }

    // Two branches the remote has, side.txt on one and main.txt on the other, and a merge of them that adds merge.txt itself.
    private static async Task Merge(TempGitRepo repo, string sideText, string mergeText)
    {
        _ = await repo.Git("checkout", "-q", "-b", "side");
        _ = await Commit(repo, "side.txt", sideText);
        _ = await repo.Git("update-ref", "refs/remotes/origin/side", "HEAD");
        _ = await repo.Git("checkout", "-q", "main");
        _ = await Commit(repo, "main.txt", "main\n");
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        _ = await repo.Git([.. Identity(), "merge", "-q", "--no-ff", "--no-commit", "side"]);
        _ = await Commit(repo, "merge.txt", mergeText);
    }

    private static async Task<string> Commit(TempGitRepo repo, string name, string text)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), text, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git([.. Identity(), "commit", "-q", "-m", "change"]);
        return await repo.Git("rev-parse", "HEAD");
    }

    private static string[] Identity() => [.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test"];
}
