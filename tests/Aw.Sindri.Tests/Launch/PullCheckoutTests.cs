using System.Diagnostics;
using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Features.PrCheckout;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Issue 6774, F7: a pull request's head and base reach the profile's checkout of its repository, from a bare origin that keeps 'refs/pull/1/head' as GitHub does.</summary>
[Lane(TestLane.Integration)]
public sealed class PullCheckoutTests : IDisposable
{
    private static readonly PullRepo _repo = new("github.com", "acme", "app");

    private readonly string _root = Directory.CreateTempSubdirectory("aw-checkout-").FullName;
    private readonly FakePullRequests _pulls = new(["github.com"]);
    private readonly string _checkout;
    private readonly string _head;
    private readonly string _base;

    public PullCheckoutTests()
    {
        var origin = Path.Combine(_root, "origin.git");
        var author = Path.Combine(_root, "author");
        _checkout = Path.Combine(_root, "checkout");
        _ = Git(_root, "init", "--quiet", "--bare", "--initial-branch=main", origin);
        _ = Git(_root, "clone", "--quiet", origin, author);
        _ = Git(author, "checkout", "--quiet", "-B", "main");
        _ = Commit(author, "first");
        _ = Git(author, "push", "--quiet", "origin", "main");
        _ = Git(_root, "clone", "--quiet", origin, _checkout);

        // why after the clone: the checkout has neither the new base commit nor the pull request's head
        _base = Commit(author, "second");
        _ = Git(author, "push", "--quiet", "origin", "main");
        _head = Commit(author, "change");
        _ = Git(author, "push", "--quiet", "origin", _head + ":refs/pull/1/head");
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

    private PullCheckoutPort Port(PullRepo origin, params string[] card) => new(new Approved(_checkout), new Origins(origin), _pulls, new GitPrHead(), new Card(card), new Mask());

    private PullCheckoutPort Port(IPrHead heads, ITextScrubber scrubber) => new(new Approved(_checkout), new Origins(_repo), _pulls, heads, new Card([]), scrubber);

    private static ValueTask<Result<PullCheckout>> Fetch(PullCheckoutPort port, string? pull = "https://github.com/acme/app/pull/1") => port.Fetch(pull, WorkflowRunId.From("review@1:1"), Token);

    [Fact]
    public async Task The_head_and_the_base_are_in_the_checkout_and_no_local_branch_moved()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);
        var before = Git(_checkout, "rev-parse", "HEAD");

        var found = await Fetch(Port(_repo));

        Assert.Equal(("https://github.com/acme/app/pull/1", "app", _head, "main", 0), (found.Value.Pull, found.Value.Repo, found.Value.Head, found.Value.Base, found.Value.Unlisted));
        Assert.Equal(["change"], found.Value.Files, StringComparer.Ordinal);
        Assert.Contains("+change", found.Value.Diff, StringComparison.Ordinal);
        Assert.Empty(found.Value.Unread);
        Assert.Equal((_head, _base, before), (Git(_checkout, "rev-parse", _head + "^{commit}"), Git(_checkout, "rev-parse", "origin/main"), Git(_checkout, "rev-parse", "HEAD")));
    }

    [Fact]
    public async Task A_binary_file_counts_as_not_read()
    {
        var author = Path.Combine(_root, "author");
        File.WriteAllBytes(Path.Combine(author, "image.bin"), [1, 0, 2, 0]);
        var head = Commit(author, "picture");
        _ = Git(author, "push", "--quiet", "origin", head + ":refs/pull/1/head");
        _ = _pulls.Add(_repo, 1, "feat/x", head);

        var found = await Fetch(Port(_repo));

        Assert.Equal(["image.bin"], found.Value.Unread, StringComparer.Ordinal);
        Assert.DoesNotContain("image.bin", found.Value.Diff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_title_and_the_description_are_redacted()
    {
        var pull = _pulls.Add(_repo, 1, "feat/x", _head);
        (pull.Title, pull.Body) = ("title hunter2", "text hunter2");

        var found = await Fetch(Port(_repo));

        Assert.Equal(("title ***", "text ***"), (found.Value.Title, found.Value.Text));
    }

    [Fact]
    public async Task A_head_that_origin_does_not_have_is_an_error()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", new string('a', 40));

        var found = await Fetch(Port(_repo));

        Assert.Equal(SindriErrors.SkillPrFetchFailed.Code, found.Error.Code);
    }

    [Fact]
    public async Task A_pull_request_of_a_repository_outside_the_profile_is_refused()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);

        var found = await Fetch(Port(new PullRepo("github.com", "acme", "other")));

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, found.Error.Code);
        Assert.Contains("sindri repo add", found.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_pull_request_named_the_cards_one_is_read()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);

        var found = await Fetch(Port(_repo, "acme/app#1"), pull: null);

        Assert.Equal("https://github.com/acme/app/pull/1", found.Value.Pull);
    }

    [Theory]
    [InlineData("has none")]
    [InlineData("acme/app#1, acme/app#2", "acme/app#1", "acme/app#2")]
    public async Task A_card_with_no_pull_request_or_several_is_refused_and_they_are_said(string said, params string[] card)
    {
        var found = await Fetch(Port(_repo, card), pull: null);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, found.Error.Code);
        Assert.Contains(said, found.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_test_run_reads_the_pull_request_and_brings_nothing_into_the_checkout()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);
        var refs = Git(_checkout, "for-each-ref");
        var fenced = GraphFence.Checkouts(Port(_repo));
        var lines = GraphTestRecorder.Begin();

        var found = await fenced.Fetch("https://github.com/acme/app/pull/1", WorkflowRunId.From("review@1:1"), Token);
        GraphTestRecorder.End();

        Assert.Equal(("app", _head, string.Empty), (found.Value.Repo, found.Value.Head, found.Value.Diff));
        Assert.Empty(found.Value.Files);
        Assert.Equal("would have: fetch the head of https://github.com/acme/app/pull/1 into its checkout", Assert.Single(lines));
        Assert.Equal(refs, Git(_checkout, "for-each-ref"));
        _ = Assert.Throws<InvalidOperationException>(() => Git(_checkout, "cat-file", "-e", _head + "^{commit}"));
    }

    // the redactor's two ways to take out more than a word: a key block's lines, and the whole text when a rule runs out of time
    [Theory]
    [InlineData("@@ -0,0 +1,3 @@\n+BEGIN\n+run();\n+END\n", "@@ -0,0 +1,3 @@\n+[REDACTED]\n")]
    [InlineData("@@ -0,0 +1 @@\n+run();\n", "[REDACTED:blocked]")]
    public async Task A_file_whose_lines_the_redaction_took_out_counts_as_not_read(string diff, string scrubbed)
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);

        var found = await Fetch(Port(new Heads([new PrFile("a.cs", diff)]), new Turns(diff, scrubbed)));

        Assert.Equal(["a.cs"], found.Value.Unread, StringComparer.Ordinal);
        Assert.Empty(found.Value.Diff);
    }

    [Fact]
    public async Task A_file_in_which_the_redaction_changed_anything_counts_as_not_read()
    {
        _ = _pulls.Add(_repo, 1, "feat/x", _head);
        // why put together here: the source of this test must not hold a marker itself
        var (open, close) = ("-----BEGIN " + "PRIVATE KEY-----", "-----END " + "PRIVATE KEY-----");
        var diff = $"@@ -0,0 +1 @@\n+var a = \"{open}\"; DeleteAll(); var b = \"{close}\";\n";

        var found = await Fetch(Port(new Heads([new PrFile("a.cs", diff)]), new RedactingScrubber(Redactor.Default)));

        Assert.Equal(["a.cs"], found.Value.Unread, StringComparer.Ordinal);
        Assert.Empty(found.Value.Diff);
    }

    [Fact]
    public async Task Many_long_paths_beside_a_long_description_still_fit_one_step_output()
    {
        var pull = _pulls.Add(_repo, 1, "feat/x", _head);
        (pull.Title, pull.Body) = (new string('\u00e9', 200), new string('\u00e9', 4000));
        List<PrFile> files = [.. Enumerable.Range(0, 300).Select(static i => new PrFile(new string('p', 200) + i.ToString(CultureInfo.InvariantCulture), string.Empty))];

        var found = await Fetch(Port(new Heads(files), new Mask()));

        var stored = PrDiff.Stored(found.Value.Title) + PrDiff.Stored(found.Value.Text) + found.Value.Files.Concat(found.Value.Unread).Sum(static p => PrDiff.Stored(p) + 1);
        Assert.InRange(stored, 1, PrDiff.OutputRoom);
        Assert.Equal(300, found.Value.Files.Count + found.Value.Unlisted);
    }

    private sealed class Heads(IReadOnlyList<PrFile> files) : IPrHead
    {
        public ValueTask<Result<PrHeadState>> Read(string repoPath, int number, string commit, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<PrFile>>> Fetch(string repoPath, int number, string commit, string baseBranch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(files));
    }

    private sealed class Turns(string from, string to) : ITextScrubber
    {
        public string Scrub(string text) => string.Equals(text, from, StringComparison.Ordinal) ? to : text;
    }

    private sealed class Card(IReadOnlyList<string> pulls) : ICardPullNames
    {
        public ValueTask<Result<IReadOnlyList<string>>> Of(WorkflowRunId run, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(pulls));
    }

    private sealed class Mask : ITextScrubber
    {
        public string Scrub(string text) => text.Replace("hunter2", "***", StringComparison.Ordinal);
    }

    private static string Commit(string directory, string message)
    {
        File.WriteAllText(Path.Combine(directory, message), message);
        _ = Git(directory, "add", "-A");
        _ = Git(directory, "-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", message);
        return Git(directory, "rev-parse", "HEAD");
    }

    private static string Git(string directory, params string[] args)
    {
        var start = new ProcessStartInfo("git", ["-C", directory, .. args]) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output.Trim() : throw new InvalidOperationException(error);
    }

    private sealed class Approved(string checkout) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken)
            => ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(new SindriProfile(1, "t", Repos: [new RepoEntry("app", checkout)]), ProfileHash.From(new string('a', 64)), "/p.yaml"));
    }

    private sealed class Origins(PullRepo repo) : IForgeRepos
    {
        public ValueTask<Result<PullRepo>> OfWorkspace(string workspace, CancellationToken cancellationToken) => ValueTask.FromResult<Result<PullRepo>>(repo);
    }
}
