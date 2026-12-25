using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetSession;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>A row's worktree when the profile writes the checkout with '~' or through a link: the two paths are compared resolved (issue 6551).</summary>
public sealed class SessionCheckoutPathTests
{
    private readonly SessionsRig _r = new();

    [Theory, Trait("Lane", "unit")]
    [InlineData("~/code/api", "/Users/sam/code/api", "/Users/sam/code/api", null)]
    [InlineData("/tmp/api", "/private/tmp/api", "/private/tmp/api", null)]
    [InlineData("/tmp/api", "/private/tmp/api", "/tmp/api", null)]
    [InlineData("/tmp/api", "/private/tmp/api", "/private/tmp/api-oneoff", "../api-oneoff")]
    public async Task The_list_and_the_single_read_compare_resolved_paths(string written, string real, string cwd, string? worktree)
    {
        await Repo(written);
        _ = _r.Locator.Link(written, real);
        _ = _r.Publish([SessionsRig.Claude() with { Cwd = cwd }]);
        using var human = _r.Human();
        var list = new ListSessionsService(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, _r.Base.Clock, new ListSessionsFacts(new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber()), _r.Home), new ListSessionsBoardScope(new ViewsHarness().Views));
        var one = new GetSessionService(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber()));

        var listed = (await list.Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;
        var read = (await one.Handle(new GetSessionRequest(new SessionRef(AgentId.From("claude-code"), SessionId.From(SessionsRig.ClaudeId))), SessionsRig.Token)).Value;

        Assert.Equal((worktree, worktree, cwd), (Assert.Single(listed.Sessions).Worktree, read.Session.Worktree, read.Cwd));
    }

    private async Task Repo(string path)
    {
        var loaded = (await _r.Base.Profiles.Latest(SessionsRig.Token)).Value!;
        _ = await _r.Base.Profiles.Save(loaded with { Profile = loaded.Profile with { Repos = [new RepoEntry("api", path)] } }, SessionsRig.Token);
    }
}
