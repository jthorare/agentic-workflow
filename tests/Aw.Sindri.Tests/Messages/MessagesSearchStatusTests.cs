using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.MessagesDoctor;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;
using static Aw.Sindri.Tests.Messages.MessageSeed;

namespace Aw.Sindri.Tests.Messages;

/// <summary>M1f (messages spec §8.2, §9.8, W17): local search over the FTS index, the status route and the messages:* doctor rows.</summary>
[Lane(TestLane.Integration)]
public sealed class MessagesSearchStatusTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Local_search_finds_every_word_and_names_each_hits_conversation()
    {
        await using var host = await Seeded();

        var answer = await Read(host, "/sindri/messages/search?q=fare%20table&scope=local");
        var hits = JsonNode.Parse(answer.Body)!["hits"]!.AsArray();

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal([(Harbor, AdaRoot), (Sam, SamAsk)], hits.Select(h => ((string)h!["conversation"]!, (string)h["ts"]!)).OrderBy(static h => h.Item1, StringComparer.Ordinal));
        Assert.Contains(hits, h => string.Equals((string)h!["text"]!, "can you ship the fare table today?", StringComparison.Ordinal));
        Assert.False((bool)JsonNode.Parse(answer.Body)!["limited"]!);
    }

    [Fact]
    public async Task Session_search_is_refused_with_auth_002_and_no_hits()
    {
        await using var host = await Seeded();

        var answer = await Read(host, "/sindri/messages/search?q=fare", session: true);
        var problem = JsonNode.Parse(answer.Body)!;

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, (string)problem["title"]!));
        Assert.Null(problem["hits"]);
        Assert.DoesNotContain("fare table", answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("C0HARBOR", answer.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("fare\" OR \"x")]
    [InlineData("NEAR(fare table, 2)")]
    [InlineData("fare* AND -table OR ^ship")]
    [InlineData("text:fare {conversation}:x")]
    [InlineData("' ; DROP TABLE messages; --")]
    [InlineData("()\":*^+-")]
    public async Task Hostile_search_text_answers_hits_or_none_and_never_an_error(string query)
    {
        await using var host = await Seeded();

        var answer = await Read(host, "/sindri/messages/search?q=" + Uri.EscapeDataString(query));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.NotNull(JsonNode.Parse(answer.Body)!["hits"]);
        Assert.Equal(4L, Count(host, "SELECT COUNT(*) FROM messages"));   // nothing was dropped
    }

    [Fact]
    public async Task A_very_long_search_text_is_cut_and_still_answers()
    {
        await using var host = await Seeded();
        var query = string.Join(' ', Enumerable.Repeat("fare", 400)) + " " + new string('x', 2000);

        var answer = await Read(host, "/sindri/messages/search?q=" + Uri.EscapeDataString(query));

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        Assert.Equal(2, JsonNode.Parse(answer.Body)!["hits"]!.AsArray().Count);   // only the first 16 words count, and each is 'fare'
    }

    [Fact]
    public async Task Search_of_the_slack_scope_is_refused_until_release_3_and_empty_text_finds_nothing()
    {
        await using var host = await Seeded();

        var slack = await Read(host, "/sindri/messages/search?q=fare&scope=slack");
        var empty = await Read(host, "/sindri/messages/search?q=%20%20");

        Assert.Equal((HttpStatusCode.BadRequest, "SND-API-013"), (slack.Status, slack.Code));
        Assert.Empty(JsonNode.Parse(empty.Body)!["hits"]!.AsArray());
    }

    [Fact]
    public async Task Status_says_not_connected_then_waiting_and_counts_the_gaps()
    {
        await using var host = await Seeded();

        var before = JsonNode.Parse((await Read(host, "/sindri/messages/status")).Body)!;
        await Connect(host.App.Services, host.Now(), Cancel);
        var after = JsonNode.Parse((await Read(host, "/sindri/messages/status", session: true)).Body)!;

        Assert.Equal(("poll", "Not connected", 1), ((string)before["path"]!, (string)before["state"]!, (int)before["gaps"]!));
        Assert.Equal(("Waiting for the first read", 1), ((string)after["state"]!, (int)after["gaps"]!));
        Assert.Null(after["lastRead"]);
    }

    [Fact]
    public void Sync_words_are_live_within_two_polls_and_offline_after()
    {
        var read = new DateTimeOffset(2026, 1, 1, 9, 41, 0, TimeSpan.Zero);

        Assert.Equal("Live (polling every 30 s)", MessagesSyncWords.Of(connected: true, read, read.AddSeconds(60), TimeZoneInfo.Utc));
        Assert.Equal("Offline: last read 09:41", MessagesSyncWords.Of(connected: true, read, read.AddMinutes(5), TimeZoneInfo.Utc));
    }

    [Fact]
    public async Task Doctor_rows_say_not_configured_until_connected_then_where_the_token_lives_and_what_the_store_holds()
    {
        await using var host = await Seeded();

        var unconnected = await Doctor(host);
        await Connect(host.App.Services, host.Now(), Cancel);
        var connected = await Doctor(host);

        Assert.Equal([MessagesDoctorChecks.TokenName, MessagesDoctorChecks.SyncName, MessagesDoctorChecks.StoreName, MessagesDoctorChecks.ModelName], unconnected.Select(static c => c.Name), StringComparer.Ordinal);
        Assert.All(unconnected, c => Assert.Equal((CheckState.Ok, MessagesDoctorChecks.NotConnected), (c.State, c.Detail)));
        Assert.Equal(("stored in the keychain", "Waiting for the first read", "2 conversations, 4 messages, 1 gaps"), (connected[0].Detail, connected[1].Detail, connected[2].Detail));
        Assert.All(connected, c => Assert.Equal(CheckState.Ok, c.State));
    }

    private static async Task<IReadOnlyList<DoctorCheck>> Doctor(GoldenHost host)
    {
        await using var scope = host.App.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var checks = new MessagesDoctorChecks(services.GetRequiredService<IConnectionStore>(), services.GetRequiredService<ILedgerReader>(), services.GetRequiredService<IMessagesStore>(), services.GetRequiredService<TimeProvider>(), new FakeEnvironment());
        return await checks.Run(Cancel);
    }

    private static async Task<GoldenHost> Seeded()
    {
        var host = await GoldenHost.Start(temporary: true, Cancel);
        await Seed(host.App.Services, host.Home, Cancel);
        return host;
    }

    private static long Count(GoldenHost host, string sql)
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(host.Home, "messages.db")};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    private static async Task<Answer> Read(GoldenHost host, string path, bool session = false)
    {
        if (!session)
        {
            return await host.Http.Ask(Get(path, Human(host.Token.Value)));
        }

        using (AsSession())   // why: Human reads the scope when it builds the headers
        {
            return await host.Http.Ask(Get(path, Human(host.Token.Value)));
        }
    }
}
