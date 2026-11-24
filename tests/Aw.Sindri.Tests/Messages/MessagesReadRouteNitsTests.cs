using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;
using static Aw.Sindri.Tests.Messages.MessageSeed;

namespace Aw.Sindri.Tests.Messages;

/// <summary>Issue #4202 (found in the review of #4193): the Messages read routes' group DM size and unread counts.</summary>
[Lane(TestLane.Integration)]
public sealed class MessagesReadRouteNitsTests
{
    private const string Trio = "G0TRIO";
    private const string TrioKey = "slack:dm:T0HARBOR/G0TRIO";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_group_dm_of_three_people_counts_as_small_so_its_question_is_in_needs_reply()
    {
        await using var host = await GoldenHost.Start(temporary: true, Cancel);
        await Seed(host.App.Services, host.Home, Cancel);
        var store = host.App.Services.GetRequiredService<IMessagesStore>();
        Assert.True((await store.PutConversation(new StoredConversation(Workspace, Trio, ConversationKind.Mpim, "trio", ExtShared: false), Cancel)).IsSuccess);
        Assert.True((await store.PutMessages(
        [
            new StoredMessage(Trio, new MessageTs("1767775000.000100"), ThreadTs: null, "U0ADA", "morning", Mine: false, NamesMe: false),
            new StoredMessage(Trio, new MessageTs("1767775100.000100"), ThreadTs: null, "U0JOI", "hi both", Mine: true, NamesMe: false),
            new StoredMessage(Trio, new MessageTs("1767775200.000100"), ThreadTs: null, "U0KIM", "can you ship the fare table today?", Mine: false, NamesMe: false),
        ], Cancel)).IsSuccess);

        var rows = JsonNode.Parse((await Read(host, "/sindri/messages/lists/needs-reply")).Body)!["rows"]!.AsArray();

        var row = rows.FirstOrDefault(r => string.Equals((string)r!["key"]!, TrioKey, StringComparison.Ordinal));
        Assert.NotNull(row);   // Members is never set today, so the group never counts as small and its question stays class 1
        Assert.Equal("directQuestion", (string)row["class"]!);
    }

    [Fact]
    public async Task A_conversations_unread_count_is_the_number_of_its_rows_in_the_unread_list()
    {
        await using var host = await GoldenHost.Start(temporary: true, Cancel);
        await Seed(host.App.Services, host.Home, Cancel);
        Exec(host.Home, $"UPDATE conversations SET read_ts = '{AdaRoot}' WHERE id = 'C0HARBOR'");   // the root is read; Kim's reply and Lee's line are past the pointer

        var unreadRows = JsonNode.Parse((await Read(host, "/sindri/messages/lists/unread")).Body)!["rows"]!.AsArray();
        var conversations = JsonNode.Parse((await Read(host, "/sindri/messages/conversations")).Body)!["conversations"]!.AsArray();

        var inHarbor = unreadRows.Count(r => ((string)r!["key"]!).Contains("/C0HARBOR/", StringComparison.Ordinal));
        var harbor = conversations.Single(c => string.Equals((string)c!["conversation"]!, Harbor, StringComparison.Ordinal));
        Assert.Equal(2, inHarbor);   // Ada's thread (its newest reply is unread) and Lee's line
        Assert.Equal(inHarbor, (int)harbor!["unread"]!);   // today the count is top-level lines only: 1
    }

    private static async Task<Answer> Read(GoldenHost host, string path) => await host.Http.Ask(Get(path, Human(host.Token.Value)));
}
