using Aw.Kernel.Testing;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.MarkAllRead;
using Aw.Sindri.Features.MoveReadPointer;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>M1h (messages spec §7.2 "Done and return", §8.2, W9): Done leaves Needs reply and a new DM brings it back; 'e' in Unread moves the local pointer only.</summary>
public sealed class DoneAndReadPointerTests : IDisposable
{
    private const string Sam = "D0SAM";
    private const string Harbor = "C0HARBOR";

    private MessagesHome? _made;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // made on first use, so the unit test touches no disk
    private MessagesHome Home => _made ??= new MessagesHome(new FakeTimeProvider(KnownInstants.Epoch));

    public void Dispose() => _made?.Dispose();

    [Fact, Trait("Lane", "unit")]
    public void Done_leaves_needs_reply_and_returns_on_a_new_dm()
    {
        var sam = new ThreadRow("slack:dm:T0HARBOR/D0SAM", ConversationKind.Dm, Sam, new MessageTs("1767776520.000100")) { Members = 2, Mine = MineReason.DirectMessage };
        var done = sam with { Done = true };

        Assert.True(MessageTriage.NeedsReply(sam));
        Assert.False(MessageTriage.NeedsReply(done));
        Assert.True(MessageTriage.ReturnsAfterDone(done, MessageAddress.DirectMessage));
        Assert.True(MessageTriage.ReturnsAfterDone(done, MessageAddress.Mention));
        Assert.True(MessageTriage.ReturnsAfterDone(done, MessageAddress.ReplyInMyThread));
        Assert.False(MessageTriage.ReturnsAfterDone(done, MessageAddress.ReactionToMine));   // a reaction to my message does not return it
        Assert.False(MessageTriage.ReturnsAfterDone(done, MessageAddress.Other));
        Assert.False(MessageTriage.ReturnsAfterDone(sam, MessageAddress.DirectMessage));   // a row that is not Done has nothing to return from
    }

    [Fact, Trait("Lane", "integration")]
    public async Task E_in_unread_moves_the_pointer_and_writes_no_home_event()
    {
        // the service's only port is messages.db: it has no ledger and no Slack client, so it can append no home.row.* event and send nothing
        await SeedSam();
        var ts = new MessageTs("1767776520.000100");

        var answer = await new MoveReadPointerService(Home.Store).Handle(new MoveReadPointerRequest(Sam, ts, ReadPointerMove.Read), Cancel);

        Assert.True(answer.IsSuccess);
        Assert.Equal((Sam, ts), (answer.Value.Conversation, answer.Value.ReadTo));
        Assert.Equal(ts.Value, Home.Scalar($"SELECT read_ts FROM conversations WHERE id = '{Sam}'"));
        Assert.Null(Home.Scalar($"SELECT last_read_ts FROM conversations WHERE id = '{Sam}'"));   // Slack's own value stays the sync's
    }

    [Fact, Trait("Lane", "integration")]
    public async Task U_marks_unread_from_a_message_by_moving_the_pointer_before_it()
    {
        await SeedSam();
        var service = new MoveReadPointerService(Home.Store);
        _ = await service.Handle(new MoveReadPointerRequest(Sam, new MessageTs("1767776520.000100"), ReadPointerMove.Read), Cancel);

        var later = await service.Handle(new MoveReadPointerRequest(Sam, new MessageTs("1767776520.000100"), ReadPointerMove.Unread), Cancel);
        var first = await service.Handle(new MoveReadPointerRequest(Sam, new MessageTs("1767776000.000100"), ReadPointerMove.Unread), Cancel);

        Assert.True(later.IsSuccess);
        Assert.Equal(new MessageTs("1767776000.000100"), later.Value.ReadTo);   // the newest message before it
        Assert.True(first.IsSuccess);
        Assert.Equal(new MessageTs("0000000000.000000"), first.Value.ReadTo);   // nothing before the first message: all of it is unread
        Assert.Equal("0000000000.000000", Home.Scalar($"SELECT read_ts FROM conversations WHERE id = '{Sam}'"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Mark_all_read_moves_every_pointer_or_none()
    {
        await SeedSam();
        await Home.Conversation("T0HARBOR", Harbor, ConversationKind.Channel);
        var service = new MarkAllReadService(Home.Store);

        var marked = await service.Handle(new MarkAllReadRequest([new ReadPointer(Sam, new MessageTs("1767776520.000100")), new ReadPointer(Harbor, new MessageTs("1767771000.000100"))], Undo: false), Cancel);
        var refused = await service.Handle(new MarkAllReadRequest([new ReadPointer(Sam, new MessageTs("1767776000.000100")), new ReadPointer("C0NOWHERE", new MessageTs("1767771000.000100"))], Undo: true), Cancel);

        Assert.True(marked.IsSuccess);
        Assert.Equal(2, marked.Value.Moved);
        Assert.True(refused.IsError);
        Assert.Equal("SND-MSG-011", refused.Error.Code);
        Assert.Equal("1767776520.000100", Home.Scalar($"SELECT read_ts FROM conversations WHERE id = '{Sam}'"));   // the refused Undo moved nothing
        Assert.Equal("1767771000.000100", Home.Scalar($"SELECT read_ts FROM conversations WHERE id = '{Harbor}'"));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_pointer_for_an_unknown_conversation_is_refused()
    {
        await SeedSam();

        var answer = await new MoveReadPointerService(Home.Store).Handle(new MoveReadPointerRequest("D0NOWHERE", new MessageTs("1767776520.000100"), ReadPointerMove.Unread), Cancel);

        Assert.True(answer.IsError);
        Assert.Equal("SND-MSG-011", answer.Error.Code);
    }

    // Sam's DM: two asks, 09:00 and 09:02 on the example's day.
    private async Task SeedSam()
    {
        await Home.Conversation("T0HARBOR", Sam, ConversationKind.Dm);
        _ = await Home.Put(
            new StoredMessage(Sam, new MessageTs("1767776000.000100"), ThreadTs: null, "U0SAM", "got a sec?", Mine: false, NamesMe: false),
            new StoredMessage(Sam, new MessageTs("1767776520.000100"), ThreadTs: null, "U0SAM", "can you ship the fare table today?", Mine: false, NamesMe: false));
    }
}
