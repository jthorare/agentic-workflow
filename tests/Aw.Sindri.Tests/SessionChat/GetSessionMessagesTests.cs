using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.SessionChat;

/// <summary>The owner reads any session's conversation (issue 7040).</summary>
[Lane(TestLane.Unit)]
public sealed class GetSessionMessagesTests
{
    private readonly SessionChatWorld _world = new();

    [Fact]
    public async Task A_session_on_sindris_tmux_gives_its_messages_and_can_be_written_to()
    {
        var read = (await _world.Read()).Value;

        Assert.Equal((SessionChatWorld.Conversation(), "idle", true), (read.Conversation, read.State, read.CanSend));
        Assert.Equal([("you", "what is left?"), ("agent", "one test")], read.Messages.Select(static m => (m.From, m.Text)));
    }

    [Theory]
    [InlineData(SessionState.Running, "working")]
    [InlineData(SessionState.Asking, "asking")]
    [InlineData(SessionState.Unknown, "unknown")]
    public async Task The_state_says_what_the_session_is_doing(SessionState state, string word)
    {
        _world.Observe(SessionChatWorld.InTmux(state: state));

        Assert.Equal(word, (await _world.Read()).Value.State);
    }

    [Fact]
    public async Task An_agent_without_a_chat_has_no_conversation()
    {
        foreach (var session in new[]
        {
            SessionChatWorld.InTmux(provider: "antigravity") with { IdKnown = false },
            SessionChatWorld.InTmux(provider: "cursor"),
            SessionChatWorld.InTmux() with { IdKnown = false },
        })
        {
            _world.Observe(session);

            var read = (await _world.Read(session: session.Ref)).Value;

            Assert.Equal((null, 0, false), (read.Conversation, read.Messages.Count, read.CanSend));
        }
    }

    [Fact]
    public async Task An_antigravity_session_shows_its_own_transcript()
    {
        _world.Observe(SessionChatWorld.InTmux(provider: "antigravity"));
        _world.Transcript.Provider = "antigravity";

        var read = (await _world.Read(session: SessionChatWorld.Ref(provider: "antigravity"))).Value;

        Assert.Equal((SessionChatWorld.Conversation(provider: "antigravity"), 2, true), (read.Conversation, read.Messages.Count, read.CanSend));
    }

    [Fact]
    public async Task A_session_whose_transcript_isnt_there_has_no_conversation()
    {
        _world.Transcript.Lines.Clear();

        var read = (await _world.Read()).Value;

        Assert.Equal((null, "idle", false), (read.Conversation, read.State, read.CanSend));
    }

    // why: Codex's id can come from a state file any agent may write, and that must not open another session's transcript
    [Fact]
    public async Task A_codex_session_that_writes_another_transcript_has_no_conversation()
    {
        _world.Observe(SessionChatWorld.InTmux(provider: "codex"));
        _ = _world.Processes.With(new ProcessEntry(1, 0, "codex", 0, 10), files: ["/x/rollout-2026-12-23T09-00-00-" + SessionChatWorld.Other + ".jsonl"]);

        Assert.Null((await _world.Read(session: SessionChatWorld.Ref(provider: "codex"))).Value.Conversation);
    }

    // why: the reader is asked by id alone, so what it found must be the asked agent's transcript
    [Fact]
    public async Task Another_agents_transcript_is_no_chat()
    {
        _world.Transcript.Provider = "codex";

        var newest = (await _world.Read()).Value;
        var older = await _world.Read(conversation: SessionChatWorld.Conversation(), before: 2);

        Assert.Equal((null, 0), (newest.Conversation, newest.Messages.Count));
        Assert.Equal(SindriErrors.SessionPlaceRefused.Code, older.Error.Code);
    }

    [Theory]
    [InlineData("default", SessionChatWorld.Tmux)]
    [InlineData("team", SessionChatWorld.Tmux)]
    [InlineData("sindri", "snd-mate")]
    public async Task A_session_outside_sindris_own_terminals_is_read_only(string socket, string tmux)
    {
        _world.Observe(SessionChatWorld.InTmux(socket: socket, tmux: tmux));

        var read = (await _world.Read()).Value;

        Assert.Equal((2, false), (read.Messages.Count, read.CanSend));
    }

    [Fact]
    public async Task A_session_in_rex_is_read_only()
    {
        _world.Observe(SessionChatWorld.InTmux() with { Host = new HostInfo("terminal", "Rex") { RexBlock = "b1" } });

        Assert.False((await _world.Read()).Value.CanSend);
    }

    [Fact]
    public async Task A_process_that_left_the_pane_is_read_only()
    {
        _world.Typing.Holds = static (_, _) => false;

        Assert.False((await _world.Read()).Value.CanSend);
    }

    // why: what is typed into a terminal goes to the agent that started the other one
    [Fact]
    public async Task An_agent_started_by_another_in_the_same_terminal_is_read_only()
    {
        _world.Observe(SessionChatWorld.InTmux(SessionChatWorld.Other, pid: 2, startTicks: 5), SessionChatWorld.InTmux());

        Assert.False((await _world.Read()).Value.CanSend);
    }

    [Fact]
    public async Task An_ended_session_keeps_its_messages_and_takes_none()
    {
        _world.End(SessionChatWorld.InTmux());

        var read = (await _world.Read()).Value;

        Assert.Equal((SessionChatWorld.Conversation(), "ended", 2, false), (read.Conversation, read.State, read.Messages.Count, read.CanSend));
    }

    [Fact]
    public async Task A_session_nobody_saw_is_not_found()
    {
        var read = await _world.Read(session: SessionChatWorld.Ref(SessionChatWorld.Other));

        Assert.Equal(SindriErrors.SessionNotFound.Code, read.Error.Code);
        Assert.Empty(_world.Transcript.Reads);
    }

    [Fact]
    public async Task After_and_before_move_through_the_conversation()
    {
        var newer = (await _world.Read(after: 1, conversation: SessionChatWorld.Conversation())).Value;
        var older = (await _world.Read(conversation: SessionChatWorld.Conversation(), before: 2)).Value;

        Assert.Equal((2L, true), (Assert.Single(newer.Messages).Seq, newer.Continues));
        Assert.Equal((1L, true), (Assert.Single(older.Messages).Seq, older.Continues));
    }

    [Fact]
    public async Task A_place_that_cant_be_used_is_refused()
    {
        var gone = await _world.Read(conversation: SessionChatWorld.Conversation(SessionChatWorld.Other), before: 2);
        var wrong = await _world.Read(conversation: SessionChatWorld.Conversation(), before: 900);
        var both = await _world.Read(after: 1, conversation: SessionChatWorld.Conversation(), before: 2);

        Assert.Equal(
            (SindriErrors.SessionConversationChanged.Code, SindriErrors.SessionPlaceRefused.Code, SindriErrors.InvalidInput.Code),
            (gone.Error.Code, wrong.Error.Code, both.Error.Code));
    }

    [Fact]
    public async Task An_agent_session_is_refused_and_a_paired_device_is_not()
    {
        var session = await _world.Read(caller: A.Caller().Session().Build());
        var phone = await _world.Read(caller: CallerContext.Remote(DeviceId.From("dev_" + new string('0', 32)), new SequentialIdGenerator()));

        Assert.Equal(SindriErrors.AuthRefused.Code, session.Error.Code);
        Assert.False(phone.IsError);
    }
}
