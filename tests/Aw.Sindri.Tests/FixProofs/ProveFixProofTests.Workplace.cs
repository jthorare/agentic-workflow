using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.FixProofs;

public sealed partial class ProveFixProofTests
{
    private const string Tree = "/repos/api/.claude/worktrees/by-hand";

    // issue 7611: the card links the launch's session name, and the launch's worktree has no id and no live session
    [Fact]
    public async Task Try_it_gets_the_worktree_of_the_agent_Sindri_started()
    {
        var card = await Card();

        Assert.Equal(("api", Folder), await Workplace(card));
    }

    [Fact]
    public async Task Try_it_gets_a_tracked_worktree_of_a_card_no_agent_was_started_for()
    {
        await Card();
        var card = await _rig.Card("b");
        var id = A.Worktree("by-hand");
        await _rig.H.Record(EventTypes.WorktreeTracked, new WorktreeTracked(id, "api", Tree, "feat/x", Session: null, card, PrimaryPr: null), "test.tracked:" + id.Value);
        await _rig.H.Boards.CatchUp();

        Assert.Equal(("api", Tree), await Workplace(card));
    }

    [Fact]
    public async Task Try_it_gets_the_folder_of_a_linked_agent_Sindri_did_not_start()
    {
        await Card();
        var card = await _rig.Card("b");
        _ = (await _rig.H.Cards().Link(new BoardCardLinking(card, BoardCardLinkKind.Session, "claude-code/abc"), Token)).Value;
        await _rig.H.Boards.CatchUp();
        var session = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("abc")), 1, 1, default, default, KnownInstants.Epoch) { Cwd = Tree };
        _running.Publish(new SessionSnapshot([session], [], [], KnownInstants.Epoch));

        Assert.Equal(("api", Tree), await Workplace(card));
    }

    [Fact]
    public async Task Try_it_gets_nothing_for_a_card_without_work()
    {
        await Card();

        Assert.Equal((null, null), await Workplace(await _rig.Card("b")));
    }

    [Fact]
    public async Task Try_it_gets_the_folder_of_a_live_session_card_that_is_not_stored()
    {
        await Card();
        var session = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("abc")), 1, 1, default, default, KnownInstants.Epoch) { Cwd = Tree };
        _running.Publish(new SessionSnapshot([session], [], [], KnownInstants.Epoch));

        var read = (await new GetWorkplaceService(Places()).Handle(new GetWorkplaceRequest("claude-code/abc", Pr: null, ["claude-code/abc"]), Token)).Value;

        Assert.Equal(("api", Tree), (read.Repo, read.Path));
    }

    private async Task<(string? Repo, string? Path)> Workplace(BoardCardId card)
    {
        var read = (await new GetWorkplaceService(Places()).Handle(new GetWorkplaceRequest(card.Value, Pr: null, []), Token)).Value;
        return (read.Repo, read.Path);
    }
}
