using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.ViewModels;
using static Aw.Sindri.Ui.Phone.Tests.SessionPage.FakeSession;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>A page opened under a stand-in id goes on under the agent's own, and never under another agent's.</summary>
[Lane(TestLane.Unit)]
public sealed class SessionFollowTests
{
    private const string StandIn = "pid-41-900";

    private readonly Dictionary<string, FakeSession> _sources = new(StringComparer.Ordinal)
    {
        [StandIn] = new FakeSession { Now = NoChat() },
        ["own"] = new FakeSession(),
    };

    private readonly List<SessionRowView> _rows = [];
    private readonly List<WallTarget> _followed = [];
    private int _lists;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static SessionRowView Row(string id, int? pid = 41, string? tmux = "sindri-k1", string? pane = "%1", string? launch = null) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: !id.StartsWith("pid-", StringComparison.Ordinal), "idle", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "sindri", 0, Terminal: null, tmux, pane, Socket: null), Lane: null, launch, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: id, pid);

    private FollowedSession Source(SameAgent? proof)
    {
        var source = new FollowedSession(
            new WallTarget("claude-code", StandIn) { Proof = proof },
            target => _sources[target.Id],
            _ =>
            {
                _lists++;
                return Task.FromResult<Result<SessionList>>(new SessionList([.. _rows], [], [], new SessionListCounts(_rows.Count, 0, 0), Empty: null, DateTimeOffset.UnixEpoch));
            });
        source.Followed = _followed.Add;
        return source;
    }

    [Fact]
    public async Task It_follows_the_same_process_in_the_same_start_to_its_own_id()
    {
        var source = Source(SameAgent.Of(Row(StandIn)));
        Assert.True(source.Seeks);
        _rows.Add(Row("own"));

        var read = await source.Read(after: null, conversation: null, Cancel);
        _ = await source.Send(new("i1", "go on", Conversation: "a"), Cancel);

        Assert.Equal("a", read.Value.Chat.Conversation);
        Assert.Equal([new WallTarget("claude-code", "own")], _followed);
        _ = Assert.Single(_sources["own"].Sent);
        Assert.False(source.Seeks);
    }

    [Theory]
    [InlineData(42, "sindri-k1", "%1", null)]
    [InlineData(41, "sindri-k2", "%1", null)]
    [InlineData(41, "sindri-k1", "%2", null)]
    [InlineData(41, "sindri-k1", "%1", "L2")]
    [InlineData(null, "sindri-k1", "%1", null)]
    public async Task It_never_follows_to_another_agent(int? pid, string tmux, string pane, string? launch)
    {
        var source = Source(SameAgent.Of(Row(StandIn)));
        _rows.Add(Row("own", pid, tmux, pane, launch));

        var read = await source.Read(after: null, conversation: null, Cancel);

        Assert.Null(read.Value.Chat.Conversation);
        Assert.Empty(_followed);
    }

    [Theory]
    [InlineData("work", null, false)]
    [InlineData("work", "L1", true)]
    [InlineData("sindri-k1", null, true)]
    [InlineData(null, "L1", false)]
    public void Only_a_start_of_Sindri_gives_a_proof(string? tmux, string? launch, bool proven) =>
        Assert.Equal(proven, SameAgent.Of(Row(StandIn, tmux: tmux, launch: launch)) is not null);

    [Fact]
    public async Task A_session_without_a_proof_reads_no_list()
    {
        var source = Source(proof: null);

        _ = await source.Read(after: null, conversation: null, Cancel);

        Assert.Equal((false, 0), (source.Seeks, _lists));
    }

    [Fact]
    public void Typed_text_goes_with_the_session_to_its_new_place()
    {
        var (first, next) = (new FakeSession(), new FakeSession());
        var memory = new MovingChatMemory(first);
        var typed = new KeptChat("then push", TypedFor: null, Conversation: null, []);
        memory.Save(typed);

        memory.Move(next);

        Assert.Equal(typed, next.Kept);
    }
}
