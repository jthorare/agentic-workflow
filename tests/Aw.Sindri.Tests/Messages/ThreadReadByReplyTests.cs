using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Messages;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>#4200: a thread read by the ts of a reply serves that reply's thread, like a Slack reply permalink.</summary>
[Lane(TestLane.Integration)]
public sealed class ThreadReadByReplyTests : IDisposable
{
    private const string Harbor = "C0HARBOR";
    private const string AdaRoot = "1767771000.000100";
    private const string KimReply = "1767771500.000100";

    private readonly MessagesHome _home = new(new FakeTimeProvider(KnownInstants.Epoch));

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task Thread_read_by_a_reply_ts_serves_its_root_thread()
    {
        await Seed();

        var read = await _home.Store.Thread(Harbor, new MessageTs(KimReply), Cancel);

        Assert.True(read.IsSuccess);
        Assert.Equal(AdaRoot, read.Value.Root.Ts.Value);
        Assert.Equal([KimReply], read.Value.Replies.Select(r => r.Ts.Value), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Thread_read_by_a_ts_that_is_neither_root_nor_reply_stays_unknown()
    {
        await Seed();

        var read = await _home.Store.Thread(Harbor, new MessageTs("1767779999.000100"), Cancel);

        Assert.True(read.IsError);
        Assert.Equal(SindriErrors.MessagesConversationUnknown.Code, read.Error.Code, StringComparer.Ordinal);
    }

    private async Task Seed()
    {
        await _home.Conversation("T0HARBOR", Harbor, ConversationKind.Channel);
        _ = await _home.Put(
            new StoredMessage(Harbor, new MessageTs(AdaRoot), new MessageTs(AdaRoot), "U0ADA", "<@U0JOI> review the fare table PR?", Mine: false, NamesMe: true),
            new StoredMessage(Harbor, new MessageTs(KimReply), new MessageTs(AdaRoot), "U0KIM", "<@U0JOI> and the group path too?", Mine: false, NamesMe: true));
    }
}
