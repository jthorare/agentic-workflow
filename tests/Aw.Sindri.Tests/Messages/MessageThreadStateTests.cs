using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;
using static Aw.Sindri.Tests.Messages.MessageSeed;

namespace Aw.Sindri.Tests.Messages;

/// <summary>#3949 (messages spec W10): the thread route and the list row say whether the store holds the whole thread, so an unread thread never shows as caught up.</summary>
[Lane(TestLane.Integration)]
public sealed class MessageThreadStateTests
{
    private const string OldRoot = "1767780000.000100";
    private const string OldReply = "1767780100.000100";
    private const string SecondReply = "1767780200.000100";
    private const string HitRoot = "1767781000.000100";
    private const string HitReply = "1767781100.000100";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_thread_with_every_reply_answers_complete()
    {
        await using var host = await Seeded();

        var (status, json) = await Thread(host, AdaRoot);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("complete", (string)json["state"]!);
        Assert.Equal("complete", (string)json["row"]!["state"]!);
    }

    [Fact]
    public async Task A_thread_known_only_from_a_search_hit_answers_partial_not_SND_MSG_011()
    {
        await using var host = await Seeded();
        _ = await host.App.Services.GetRequiredService<IMessagesStore>().PutMessages(
            [new StoredMessage(Harbor, new MessageTs(HitReply), new MessageTs(HitRoot), "U0ADA", "<@U0JOI> still there?", Mine: false, NamesMe: true) { Partial = true }], Cancel);

        var (status, json) = await Thread(host, HitRoot);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("partial", (string)json["state"]!);
        Assert.Equal([HitReply], ((JsonArray)json["replies"]!).Select(l => (string)l!["ts"]!), StringComparer.Ordinal);
        Assert.Equal("partial", (string)json["row"]!["state"]!);
    }

    [Fact]
    public async Task A_thread_whose_reply_is_missing_answers_behind()
    {
        await using var host = await Seeded();
        _ = await host.App.Services.GetRequiredService<IMessagesStore>().PutMessages(
        [
            new StoredMessage(Harbor, new MessageTs(OldRoot), new MessageTs(OldRoot), "U0ADA", "<@U0JOI> two replies in", Mine: false, NamesMe: true)
            {
                ReplyCount = 2,
                LatestReplyTs = new MessageTs(SecondReply),
            },
            new StoredMessage(Harbor, new MessageTs(OldReply), new MessageTs(OldRoot), "U0KIM", "first", Mine: false, NamesMe: false),
        ], Cancel);

        var (status, json) = await Thread(host, OldRoot);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("behind", (string)json["state"]!);
        Assert.Equal("behind", (string)json["row"]!["state"]!);
    }

    [Fact]
    public async Task A_list_row_carries_the_thread_state()
    {
        await using var host = await Seeded();
        _ = await host.App.Services.GetRequiredService<IMessagesStore>().PutMessages(
            [new StoredMessage(Harbor, new MessageTs(HitReply), new MessageTs(HitRoot), "U0ADA", "<@U0JOI> still there?", Mine: false, NamesMe: true) { Partial = true }], Cancel);

        var rows = await host.Http.Ask(Get("/sindri/messages/lists/unread", Human(host.Token.Value)));
        var states = JsonNode.Parse(rows.Body)!["rows"]!.AsArray().ToDictionary(r => (string)r!["key"]!, r => (string)r!["state"]!, StringComparer.Ordinal);

        Assert.Equal("partial", states[$"slack:thread:{Workspace}/{Harbor}/{HitRoot}"]);
        Assert.Equal("complete", states[HarborKey]);
        Assert.Equal("complete", states[SamKey]);
    }

    private static async Task<GoldenHost> Seeded()
    {
        var host = await GoldenHost.Start(temporary: true, Cancel);
        await Seed(host.App.Services, host.Home, Cancel);
        return host;
    }

    private static async Task<(HttpStatusCode Status, JsonNode Json)> Thread(GoldenHost host, string root)
    {
        var answer = await host.Http.Ask(Get($"/sindri/messages/threads/{Harbor}/{root}", Human(host.Token.Value)));
        return (answer.Status, JsonNode.Parse(answer.Body)!);
    }
}
