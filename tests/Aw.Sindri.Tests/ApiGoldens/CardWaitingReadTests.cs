using System.Text.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>What the card read over HTTP shows of a reply that waits (issue 6030, #6386).</summary>
[Trait("Lane", "integration")]
public sealed class CardWaitingReadTests
{
    private const string Id = "11111111-1111-4111-8111-111111111111";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_read_right_after_the_answer_names_the_reply()
    {
        var files = new FakeLaunchFiles();
        _ = files.Reporting.Add(BoardWriteScenarios._launch);
        await using var host = await Start(files);
        var (human, body) = await Card(host);

        var answer = await Post(host, human, body);
        var read = await Read(host, human);

        Assert.Equal("queued", answer.GetProperty("outcome").GetString());
        Assert.Equal(Id, read.GetProperty("reply").GetProperty("waiting")[0].GetProperty("replyId").GetString());
    }

    [Fact]
    public async Task A_delivered_reply_is_in_the_history_with_its_id()
    {
        var files = new FakeLaunchFiles();
        _ = files.Reporting.Add(BoardWriteScenarios._launch);
        await using var host = await Start(files);
        var (human, body) = await Card(host);
        _ = await Post(host, human, body);

        files.EndTurn(BoardWriteScenarios._launch, host.Now());
        await using (var scope = host.App.Services.CreateAsyncScope())
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<ICardWakeDelivery>().Pass(Token)).IsSuccess);
        }

        var replies = new List<string?>();
        for (var i = 0; i < 50 && replies.Count == 0; i++)
        {
            await ViewScenarios.CatchUp(host, Token);
            replies = [.. (await Read(host, human)).GetProperty("replies").EnumerateArray().Select(static r => r.GetProperty("replyId").GetString())];
        }

        Assert.Equal([Id], replies);
    }

    [Fact]
    public async Task A_stopped_agent_that_can_come_back_takes_a_reply_that_waits()
    {
        var files = new FakeLaunchFiles();
        _ = files.Reporting.Add(BoardWriteScenarios._launch);
        await using var host = await Start(files);
        var (human, body) = await Card(host);
        await Stop(host);

        var before = (await Read(host, human)).GetProperty("reply");
        var target = before.GetProperty("target").GetString();
        var sent = body[..body.IndexOf("\"expectedTarget\"", StringComparison.Ordinal)] + $"\"expectedTarget\":\"{target}\",\"accepts\":[\"queued\"]}}";
        var answer = (await host.Http.Ask(Callers.CallerRequests.Post($"/sindri/boards/cards/{BoardWriteScenarios._card.Value}/reply", sent, human))).Body;

        Assert.True(before.GetProperty("canWait").GetBoolean());
        Assert.Contains("\"queued\"", answer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stopped_agent_that_never_reported_its_turns_is_not_offered_to_wait_for()
    {
        await using var host = await Start(new FakeLaunchFiles());
        var (human, _) = await Card(host);
        await Stop(host);

        var reply = (await Read(host, human)).GetProperty("reply");

        Assert.False(reply.TryGetProperty("canWait", out var can) && can.GetBoolean());
    }

    [Fact]
    public async Task An_older_client_is_never_told_queued_for_a_stopped_agent()
    {
        var files = new FakeLaunchFiles();
        _ = files.Reporting.Add(BoardWriteScenarios._launch);
        await using var host = await Start(files);
        var (human, body) = await Card(host);
        await Stop(host);
        var target = (await Read(host, human)).GetProperty("reply").GetProperty("target").GetString();
        var sent = body[..body.IndexOf("\"expectedTarget\"", StringComparison.Ordinal)] + $"\"expectedTarget\":\"{target}\"}}";

        var answer = (await host.Http.Ask(Callers.CallerRequests.Post($"/sindri/boards/cards/{BoardWriteScenarios._card.Value}/reply", sent, human))).Body;

        Assert.DoesNotContain("\"queued\"", answer, StringComparison.Ordinal);
        Assert.False((await Read(host, human)).GetProperty("reply").TryGetProperty("waiting", out var waiting) && waiting.GetArrayLength() > 0);
    }

    private static async Task Stop(GoldenHost host)
    {
        var ended = new SessionEnded(BoardWriteScenarios._launch, SessionEndReason.Exit, ExitCode: 0);
        await ViewScenarios.Append(host, EventTypes.SessionEnded, ended, "session.ended:" + BoardWriteScenarios._launch.Value, Token);
        await ViewScenarios.CatchUp(host, Token);
    }

    private static Task<GoldenHost> Start(FakeLaunchFiles files) =>
        GoldenHost.Start(temporary: true, Token, ItemScenarios.ProfileYaml, extra: services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<ILaunchFiles>(files));
            _ = services.Replace(ServiceDescriptor.Singleton<ICardReplyTerminal>(new BoardWriteScenarios.OpenTerminal(CardReplySend.Sent)));
        });

    private static async Task<((string Name, string Value)[] Human, string Body)> Card(GoldenHost host)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(BoardId.From("brd-golden"), "Golden", DefaultBoard.Columns, Repo: null), "board.created:brd-golden", Token);
        var human = ItemScenarios.Human(host);
        var body = await BoardWriteScenarios.Replying(host, human, Token);
        return (human, body[..^1] + ""","accepts":["queued"]}""");
    }

    private static async Task<JsonElement> Post(GoldenHost host, (string Name, string Value)[] human, string body) =>
        Json((await host.Http.Ask(Callers.CallerRequests.Post($"/sindri/boards/cards/{BoardWriteScenarios._card.Value}/reply", body, human))).Body);

    private static async Task<JsonElement> Read(GoldenHost host, (string Name, string Value)[] human) =>
        Json((await host.Http.Ask(Get($"/sindri/board-cards/{BoardWriteScenarios._card.Value}", human))).Body);

    private static JsonElement Json(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }
}
