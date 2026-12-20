using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.AttachArtifact;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.AttachArtifact;

/// <summary>'sindri artifact attach' (control plane hardening PR 6): one marker-keyed PR comment per content set, the owner's or a workflow's to post, never a session's.</summary>
[Lane(TestLane.Unit)]
public sealed class AttachArtifactServiceTests
{
    private static readonly PullRepo _repo = new("github.com", "acme", "widgets");
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"><script>alert(1)</script><rect width=\"4\" height=\"4\"/></svg>";

    private static CallerContext Caller(CallerClass kind) =>
        new(kind, Terminal: kind == CallerClass.Human, kind == CallerClass.Human ? "owner" : "session:s1", CommandId.From(new Guid(1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1])), CorrelationId.From(new Guid(2, 0, 0, [0, 0, 0, 0, 0, 0, 0, 2])), Repo: null);

    private static (AttachArtifactService Service, FakePullRequests Pulls) Make(CallerClass kind = CallerClass.Human)
    {
        var pulls = Seeded();
        return (new AttachArtifactService(new FixedCallerContextAccessor(Caller(kind)), pulls, new PassThroughScrubber()), pulls);
    }

    private static FakePullRequests Seeded()
    {
        var pulls = new FakePullRequests(["github.com"]);
        _ = pulls.Add(_repo, 42, "feat/x", new string('a', 40));
        return pulls;
    }

    private static AttachedFile File(string name, byte[] bytes) => new(name, Convert.ToBase64String(bytes));

    private static AttachedFile Text(string name, string text) => File(name, Encoding.UTF8.GetBytes(text));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ArtifactAttachCommand_PostsIdempotentMarkerCommentToPr()
    {
        var (service, pulls) = Make();
        var request = new AttachArtifactRequest("42", "acme/widgets", [File("shot.png", _png), Text("flow.svg", Svg)]);

        var first = await service.Handle(request, Token);
        var second = await service.Handle(request, Token);

        Assert.True(first.Value.Posted);
        Assert.False(second.Value.Posted);
        Assert.Equal(first.Value.Marker, second.Value.Marker);
        Assert.Equal("https://github.com/acme/widgets/pull/42", first.Value.Link);
        Assert.Equal(2, pulls.Calls.Count(c => c == "Reply"));
    }

    [Fact]
    public async Task The_comment_lists_each_file_and_embeds_only_sanitized_svg()
    {
        var pulls = Seeded();
        var service = new AttachArtifactService(new FixedCallerContextAccessor(Caller(CallerClass.Human)), pulls, new PassThroughScrubber());

        var answer = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [File("shot.png", _png), Text("flow.svg", Svg)]), Token);

        var reply = Assert.Single(pulls.Replies);
        Assert.Equal("pull", reply.ThreadKey);
        Assert.StartsWith("sindri-artifact:", reply.Marker, StringComparison.Ordinal);
        Assert.Contains($"<!-- sindri-artifact:{reply.Marker["sindri-artifact:".Length..]} -->", reply.Text, StringComparison.Ordinal);
        Assert.Contains("shot.png", reply.Text, StringComparison.Ordinal);
        Assert.Contains(answer.Value.Files[0].Sha256, reply.Text, StringComparison.Ordinal);
        Assert.Contains("```svg", reply.Text, StringComparison.Ordinal);
        Assert.Contains("<rect", reply.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("script", reply.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("onload", reply.Text, StringComparison.Ordinal);
        Assert.False(answer.Value.Files[0].Inlined);
        Assert.True(answer.Value.Files[1].Inlined);
    }

    [Fact]
    public async Task A_proof_over_60_kb_is_listed_but_not_embedded()
    {
        var pulls = Seeded();
        var service = new AttachArtifactService(new FixedCallerContextAccessor(Caller(CallerClass.Human)), pulls, new PassThroughScrubber());
        var big = "<p>" + new string('x', 61 * 1024) + "</p>";

        var answer = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [Text("big.html", big)]), Token);

        Assert.False(answer.Value.Files[0].Inlined);
        Assert.DoesNotContain("xxxxxxxxxx", pulls.Replies[0].Text, StringComparison.Ordinal);
        Assert.Contains("big.html", pulls.Replies[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fence_is_longer_than_any_backtick_run_in_the_content()
    {
        var pulls = Seeded();
        var service = new AttachArtifactService(new FixedCallerContextAccessor(Caller(CallerClass.Human)), pulls, new PassThroughScrubber());

        _ = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [Text("a.html", "<pre>```` end ```` </pre>")]), Token);

        Assert.Contains("`````html", pulls.Replies[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_marker_names_the_content_set_not_the_order()
    {
        var one = Seeded();
        var two = Seeded();
        var caller = new FixedCallerContextAccessor(Caller(CallerClass.Human));

        _ = await new AttachArtifactService(caller, one, new PassThroughScrubber()).Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [File("shot.png", _png), Text("flow.svg", Svg)]), Token);
        _ = await new AttachArtifactService(caller, two, new PassThroughScrubber()).Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [Text("flow.svg", Svg), File("shot.png", _png)]), Token);
        var other = Seeded();
        _ = await new AttachArtifactService(caller, other, new PassThroughScrubber()).Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, Files: [File("shot.png", _png)]), Token);

        Assert.Equal(one.Replies[0].Marker, two.Replies[0].Marker, StringComparer.Ordinal);
        Assert.NotEqual(one.Replies[0].Marker, other.Replies[0].Marker, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_session_is_refused_and_nothing_is_posted()
    {
        var (service, pulls) = Make(CallerClass.Session);

        var answer = await service.Handle(new AttachArtifactRequest("42", "acme/widgets", [File("shot.png", _png)]), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, answer.Error.Code);
        Assert.Empty(pulls.Calls);
    }

    [Fact]
    public async Task A_workflow_service_may_attach()
    {
        var (service, _) = Make(CallerClass.Service);

        Assert.True((await service.Handle(new AttachArtifactRequest("42", "acme/widgets", [File("shot.png", _png)]), Token)).IsSuccess);
    }

    [Fact]
    public async Task A_bad_file_refuses_the_whole_call_before_anything_is_posted()
    {
        var (service, pulls) = Make();

        var answer = await service.Handle(new AttachArtifactRequest("42", "acme/widgets", [File("shot.png", _png), Text("evil.png", "<svg/>")]), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, answer.Error.Code);
        Assert.Empty(pulls.Calls);
    }

    [Theory]
    [InlineData("42", null)]
    [InlineData("42", "not-a-repo")]
    [InlineData("abc", "acme/widgets")]
    [InlineData("0", "acme/widgets")]
    public async Task A_number_needs_a_repo_and_both_must_be_well_formed(string pr, string? repo)
    {
        var (service, pulls) = Make();

        var answer = await service.Handle(new AttachArtifactRequest(pr, repo, [File("shot.png", _png)]), Token);

        Assert.Equal(SindriErrors.InvalidInput.Code, answer.Error.Code);
        Assert.Empty(pulls.Calls);
    }

    [Fact]
    public async Task No_files_and_bad_base64_are_refused()
    {
        var (service, _) = Make();

        Assert.Equal(SindriErrors.InvalidInput.Code, (await service.Handle(new AttachArtifactRequest("42", "acme/widgets", []), Token)).Error.Code);
        Assert.Equal(SindriErrors.InvalidInput.Code, (await service.Handle(new AttachArtifactRequest("42", "acme/widgets", [new AttachedFile("a.png", "***")]), Token)).Error.Code);
    }

    [Fact]
    public async Task A_forge_error_is_returned()
    {
        var (service, _) = Make();

        var answer = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/999", Repo: null, Files: [File("shot.png", _png)]), Token);

        Assert.True(answer.IsError);
    }

    [Fact]
    public async Task The_comment_stays_under_the_forge_limit_and_says_which_files_it_only_lists()
    {
        var pulls = Seeded();
        var service = new AttachArtifactService(new FixedCallerContextAccessor(Caller(CallerClass.Human)), pulls, new PassThroughScrubber());
        var files = Enumerable.Range(0, 4).Select(i => Text("p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".html", "<p>" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + new string('x', 50 * 1024) + "</p>")).ToList();

        var answer = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, files), Token);

        var text = pulls.Replies[0].Text;
        Assert.True(text.Length < 65_536, "comment is too long");
        Assert.Equal(1, answer.Value.Files.Count(f => f.Inlined));
        Assert.Contains("listed only", text, StringComparison.Ordinal);
        foreach (var f in answer.Value.Files)
        {
            Assert.Contains(f.Sha256, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Long_names_count_toward_the_comment_size_and_too_many_files_are_refused()
    {
        var pulls = Seeded();
        var service = new AttachArtifactService(new FixedCallerContextAccessor(Caller(CallerClass.Human)), pulls, new PassThroughScrubber());
        var longName = new string('n', 90);
        var files = Enumerable.Range(0, AttachArtifactService.MaxFiles).Select(i => Text(longName + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + ".svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"1\" height=\"1\"/>" + new string(' ', 1200) + "</svg>")).ToList();

        var answer = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, files), Token);
        var tooMany = await service.Handle(new AttachArtifactRequest("https://github.com/acme/widgets/pull/42", Repo: null, [.. files, Text("extra.svg", Svg)]), Token);

        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : null);
        Assert.True(pulls.Replies[0].Text.Length < 65_536, "comment is too long");
        Assert.True(tooMany.IsError);
    }
}
