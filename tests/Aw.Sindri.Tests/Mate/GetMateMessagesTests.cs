using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>Reading the Mate's conversation (issue 5668).</summary>
[Lane(TestLane.Unit)]
public sealed class GetMateMessagesTests
{
    private readonly MateChatWorld _world = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_says_who_said_what_and_hides_sindris_own_first_message()
    {
        Said(new(1, Yours: true, At(1), MateSession.WatchTask), new(2, Yours: false, At(2), "Watching."), new(3, Yours: true, At(3), "what is blocked?"));

        var read = await Read();

        Assert.Equal([(2L, "mate", "Watching.", false), (3L, "you", "what is blocked?", false)], read.Messages.Select(static m => (m.Seq, m.From, m.Text, m.Cut)));
        Assert.Equal((MateChatWorld.Conversation(), "idle", false, false), (read.Conversation, read.State, read.Earlier, read.More));
    }

    [Fact]
    public async Task It_hides_what_sindri_says_to_a_mate_that_resumes()
    {
        Said(new(1, Yours: true, At(1), MateSession.WatchAgainTask), new(2, Yours: false, At(2), "Watching again."));

        Assert.Equal("Watching again.", Assert.Single((await Read()).Messages).Text);
    }

    [Theory]
    [InlineData(SessionState.Running, "working")]
    [InlineData(SessionState.Asking, "asking")]
    [InlineData(SessionState.Idle, "idle")]
    [InlineData(SessionState.Unknown, "unknown")]
    public async Task It_says_what_the_mate_is_doing(SessionState state, string expected)
    {
        _world.Observe(MateChatWorld.InTmux(state: state));

        Assert.Equal(expected, (await Read()).State);
    }

    [Fact]
    public async Task Only_what_comes_after_the_callers_last_message_is_sent()
    {
        Said(new(1, Yours: true, At(1), "one"), new(2, Yours: false, At(2), "two"));

        Assert.Equal([2L], (await Read(1, MateChatWorld.Conversation())).Messages.Select(static m => m.Seq));
        Assert.Empty((await Read(2, MateChatWorld.Conversation())).Messages);
    }

    // why: places are per file, so the place of an old conversation would hide the start of the new one
    [Fact]
    public async Task A_place_in_another_conversation_is_ignored()
    {
        Said(new MateLine(1, Yours: true, At(1), "one"));

        Assert.Equal([1L], (await Read(900, MateChatWorld.Conversation("before"))).Messages.Select(static m => m.Seq));
        Assert.Equal([1L], (await Read(900)).Messages.Select(static m => m.Seq));
    }

    // why: a restart resumes the old transcript (issue 5966), and a chat that starts over would show its messages twice
    [Fact]
    public async Task A_mate_that_resumed_its_conversation_goes_on_after_the_callers_place()
    {
        Said(new(1, Yours: true, At(1), "one"), new(2, Yours: false, At(2), "two"));
        _world.Observe(MateChatWorld.InTmux(startTicks: 20, pid: 2));

        var read = await Read(1, MateChatWorld.Conversation());

        Assert.Equal([2L], read.Messages.Select(static m => m.Seq));
        Assert.Equal((MateChatWorld.Conversation(pid: 2, startTicks: 20), true), (read.Conversation, read.Continues));
    }

    [Fact]
    public async Task Only_the_same_transcript_continues()
    {
        Said(new MateLine(1, Yours: true, At(1), "one"));

        Assert.True((await Read(1, MateChatWorld.Conversation())).Continues);
        Assert.False((await Read(1, MateChatWorld.Conversation("before"))).Continues);
        Assert.False((await Read(1, "x")).Continues);
        Assert.False((await Read()).Continues);
    }

    [Fact]
    public async Task A_very_long_text_loses_its_start_and_says_so()
    {
        Said(new MateLine(1, Yours: false, At(1), "\U0001F600" + new string('x', 19_999)), new MateLine(2, Yours: false, At(2), new string('y', 20_000)));

        var read = await Read();

        Assert.Equal((19_999, true), (read.Messages[0].Text.Length, read.Messages[0].Cut));   // why: never half of a character of two units
        Assert.Equal((20_000, false), (read.Messages[1].Text.Length, read.Messages[1].Cut));
    }

    [Fact]
    public async Task Without_a_mate_there_is_no_conversation()
    {
        _world.Observe();

        var read = await Read();

        Assert.Equal((null, "unknown", 0), (read.Conversation, read.State, read.Messages.Count));
        Assert.Empty(_world.Transcript.Reads);
    }

    [Fact]
    public async Task A_mate_that_has_said_nothing_yet_has_an_empty_conversation()
    {
        var read = await Read();

        Assert.Equal((MateChatWorld.Conversation(), 0), (read.Conversation, read.Messages.Count));
    }

    [Fact]
    public async Task Older_messages_come_before_the_asked_place_with_the_next_one()
    {
        Said([.. Enumerable.Range(1, 120).Select(static i => new MateLine(i, Yours: false, At(i), "m"))]);

        var read = await Read(conversation: MateChatWorld.Conversation(), before: 71);

        Assert.Equal((50, 21L, 70L), (read.Messages.Count, read.Messages[0].Seq, read.Messages[^1].Seq));
        Assert.Equal((true, 21L, false, true), (read.Earlier, read.Before, read.More, read.Continues));
        Assert.Equal((MateChatWorld.Conversation(), "idle"), (read.Conversation, read.State));
    }

    // why: the next place comes from the transcript, so a page that is only Sindri's own message still moves back
    [Fact]
    public async Task A_page_with_only_hidden_messages_still_gives_the_next_place()
    {
        Said([new(1, Yours: false, At(0), "old"), .. Enumerable.Range(2, 50).Select(static i => new MateLine(i, Yours: true, At(i), MateSession.WatchTask)), new(52, Yours: false, At(52), "new")]);

        var read = await Read(conversation: MateChatWorld.Conversation(), before: 52);

        Assert.Equal((0, true, 2L), (read.Messages.Count, read.Earlier, read.Before));
    }

    [Fact]
    public async Task A_newest_or_after_read_has_no_next_place()
    {
        Said([.. Enumerable.Range(1, 60).Select(static i => new MateLine(i, Yours: false, At(i), "m"))]);

        Assert.Null((await Read()).Before);
        Assert.Null((await Read(3, MateChatWorld.Conversation())).Before);
    }

    // why: without a message there is no seq to go on from, and the chat would look empty for good (issue 6936)
    [Fact]
    public async Task A_newest_read_with_only_hidden_messages_gives_the_next_place()
    {
        Said([new(1, Yours: false, At(0), "old"), .. Enumerable.Range(2, 50).Select(static i => new MateLine(i, Yours: true, At(i), MateSession.WatchTask))]);

        var read = await Read();

        Assert.Equal((0, true, 2L), (read.Messages.Count, read.Earlier, read.Before));
    }

    [Theory]
    [InlineData(2L, "same", 1L, "SND-CLI-003")]
    [InlineData(null, null, 1L, "SND-CLI-003")]
    [InlineData(null, "before", 1L, "SND-MATE-010")]
    [InlineData(null, "same", 900L, "SND-MATE-014")]
    public async Task A_before_that_cant_be_answered_is_refused(long? after, string? conversation, long before, string code)
    {
        Said(new MateLine(1, Yours: true, At(1), "one"));
        var name = conversation switch { "same" => MateChatWorld.Conversation(), null => null, _ => MateChatWorld.Conversation(conversation) };

        var read = await _world.Read().Handle(new GetMateMessagesRequest(after, name, before), Token);

        Assert.Equal(code, read.Error.Code);
    }

    [Fact]
    public async Task Without_a_mate_there_is_nothing_to_read_older_messages_of()
    {
        _world.Observe();

        var read = await _world.Read().Handle(new GetMateMessagesRequest(Conversation: MateChatWorld.Conversation(), Before: 5), Token);

        Assert.Equal("SND-MATE-009", read.Error.Code);
        Assert.Empty(_world.Transcript.EarlierReads);
    }

    private void Said(params MateLine[] lines) => _world.Transcript.Lines[MateChatWorld.Session] = lines;

    private static DateTimeOffset At(int second) => KnownInstants.Epoch.AddSeconds(second);

    private async Task<GetMateMessagesResponse> Read(long? after = null, string? conversation = null, long? before = null) =>
        (await _world.Read().Handle(new GetMateMessagesRequest(after, conversation, before), Token)).Value;
}
