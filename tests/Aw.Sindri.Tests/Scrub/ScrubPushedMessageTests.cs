using Aw.Kernel.Testing;
using Aw.Sindri.Features.Scrub;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Scrub;

/// <summary>
/// What the scan of outgoing commits reads besides the added lines (issue 6266), against a real throwaway repo: a push publishes each commit's message too, and the scan before Sindri's own push counts a
/// commit as outgoing until the remote the push goes to has it.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ScrubPushedMessageTests
{
    private const string Zeros = "0000000000000000000000000000000000000000";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_secret_in_a_commit_message_is_refused_like_one_in_a_file()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", "plain\n", "note\n\nkey " + ScrubFixtures.Secret);

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Pushed, Repo: repo.Path, Pushed: [$"{sha}:{Zeros}"]), Token);

        Assert.True(done.IsError, "the secret in the commit message passed the scan");
        Assert.Equal("SND-SCRUB-007", done.Error.Code);
        Assert.Contains($"{sha[..12]} commit message:3", done.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ScrubFixtures.Secret, done.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_clean_commit_message_passes()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", "plain\n", "note");

        var done = await ScrubRig.Service().Handle(new ScrubRequest(ScrubMode.Pushed, Repo: repo.Path, Pushed: [$"{sha}:{Zeros}"]), Token);

        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : string.Empty);
    }

    [Fact]
    public async Task The_scan_before_sindris_own_push_reads_a_commit_that_only_another_remote_has()
    {
        using var repo = await Pushed();
        var sha = await Commit(repo, "f.txt", $"k = \"{ScrubFixtures.Secret}\"\n", "change");
        _ = await repo.Git("update-ref", "refs/remotes/backup/main", "HEAD");

        var done = await ScrubRig.Pushed().Outgoing(repo.Path, sha, remoteSha: null, Token);

        Assert.True(done.IsError, "a commit that origin does not have passed without a scan");
        Assert.Equal("SND-SCRUB-007", done.Error.Code);
        Assert.Contains($"{sha[..12]} f.txt:1", done.Error.Message, StringComparison.Ordinal);
    }

    // A repo whose one commit origin has.
    private static async Task<TempGitRepo> Pushed()
    {
        var repo = await TempGitRepo.Create();
        _ = await repo.Git("update-ref", "refs/remotes/origin/main", "HEAD");
        return repo;
    }

    private static async Task<string> Commit(TempGitRepo repo, string name, string text, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo.Path, name), text, Token);
        _ = await repo.Git("add", name);
        _ = await repo.Git([.. IsolatedGit.NoHooks, "-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "-m", message]);
        return await repo.Git("rev-parse", "HEAD");
    }
}
