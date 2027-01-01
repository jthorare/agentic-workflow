using System.Diagnostics;
using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Whether a PR's head on origin holds an address-review fix (SND-REVIEW-HEAD), over a bare origin whose 'refs/pull/5/head' the test moves as GitHub would.</summary>
[Lane(TestLane.Integration)]
public sealed class PrPublicationTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aw-publication-").FullName;
    private readonly string _origin;
    private readonly string _work;
    private readonly string _reviewed;

    public PrPublicationTests()
    {
        _origin = Path.Combine(_root, "origin.git");
        _work = Path.Combine(_root, "work");
        _ = Git(_root, "init", "--quiet", "--bare", _origin);
        _ = Git(_root, "clone", "--quiet", _origin, _work);
        _reviewed = Commit("reviewed");
        Publish(_reviewed);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_fix_that_never_left_the_checkout_is_not_published()
    {
        var fix = Commit("fix");   // the push was refused, failed, or GitHub has not moved the PR ref yet

        var state = await Check(fix);

        Assert.Equal(new PrPublicationState(_reviewed, Holds: false), state);
    }

    [Fact]
    public async Task An_unrelated_push_is_not_the_fix()
    {
        var fix = Commit("fix");
        _ = Git(_work, "checkout", "--quiet", "--detach", _reviewed);
        var other = Commit("somebody else");
        Publish(other);

        var state = await Check(fix);

        Assert.Equal(new PrPublicationState(other, Holds: false), state);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_fix_is_published_when_the_head_is_it_or_descends_from_it(bool more)
    {
        var fix = Commit("fix");
        var head = more ? Commit("on top of the fix") : fix;
        Publish(head);

        var state = await Check(fix);

        Assert.Equal(new PrPublicationState(head, Holds: true), state);
    }

    [Fact]
    public async Task A_fix_rebased_onto_somebody_elses_commit_is_published()
    {
        var fix = Commit("fix");
        _ = Git(_work, "checkout", "--quiet", "--detach", _reviewed);
        _ = Commit("somebody else");
        _ = Git(_work, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "cherry-pick", fix);
        var head = Git(_work, "rev-parse", "HEAD");
        Publish(head);

        var state = await Check(fix);

        Assert.Equal(new PrPublicationState(head, Holds: true), state);
    }

    [Fact]
    public async Task The_wait_outlasts_a_late_update_and_a_new_watcher_reads_the_same()
    {
        var fix = Commit("fix");
        var reads = 0;

        var state = await Watching().Await(new PrPublication(_work, 5, fix), () =>
        {
            if (++reads == 3)
            {
                Publish(fix);
            }
        }, Token);

        Assert.True(state.Holds);
        Assert.Equal(3, reads);
        Assert.Equal(state, await Check(fix));   // a restarted worker holds nothing: it reads again
    }

    [Fact]
    public async Task An_origin_that_cannot_be_read_holds_nothing()
    {
        var state = await Watching().Check(new PrPublication(_work, 6, _reviewed), Token);

        Assert.Equal(new PrPublicationState(Head: null, Holds: false), state);
    }

    private static SkillPublicationWatching Watching() => new(new GitPrHead(), AgentRuntimeOptions.Default with { PublicationPoll = TimeSpan.FromMilliseconds(10) }, TimeProvider.System, repos: null, pulls: null);

    private Task<PrPublicationState> Check(string commit) => Watching().Check(new PrPublication(_work, 5, commit), Token);

    private string Commit(string message)
    {
        File.WriteAllText(Path.Combine(_work, message.Replace(' ', '-')), message);
        _ = Git(_work, "add", "-A");
        _ = Git(_work, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", message);
        return Git(_work, "rev-parse", "HEAD");
    }

    private void Publish(string sha) => Git(_work, "push", "--quiet", "--force", "origin", sha + ":refs/pull/5/head");

    private static string Git(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git", ["-C", directory, .. args]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output.Trim() : throw new InvalidOperationException(error);
    }
}
