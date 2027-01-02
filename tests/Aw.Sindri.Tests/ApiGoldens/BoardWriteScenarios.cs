using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>A card reply and its release, which need a live agent terminal beside the ledger.</summary>
internal static class BoardWriteScenarios
{
    private const string Reply = "boards-cards-card-reply";
    private const string Release = "boards-cards-card-reply-release";
    private const string Read = "board-cards-card";
    private const string Proof = "board-cards-card-proof";
    private const string Cancel = "agents-wake-cancel";
    private const string Ended = "agents-ended-together";
    private const string Back = "agents-bring-back";
    private const string ReplyId = "11111111-1111-4111-8111-111111111111";

    private static readonly BoardId _board = BoardId.From("brd-golden");
    internal static readonly BoardCardId _card = BoardCardId.From("crd-golden");
    internal static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('0', 31) + "7");

    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Reply, "delivered"), (Reply, "queued"), (Release, "released"), (Read, "waiting"), (Read, "agent"), (Proof, "proof"), (Cancel, "cancelled"), (Ended, "ended"), (Ended, "none"), (Back, "coming-back")];

    public static Task<GoldenHost> Start(string slug, CancellationToken ct)
    {
        // why: an uncertain first send is what leaves something to release
        var sends = slug == Release ? CardReplySend.Unknown : CardReplySend.Sent;
        return GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => services.Replace(ServiceDescriptor.Singleton<ICardReplyTerminal>(new OpenTerminal(sends))));
    }

    public static async Task<string> Answer(GoldenHost host, string slug, string scenario, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", DefaultBoard.Columns, Repo: null), "board.created:" + _board.Value, ct);
        var human = ItemScenarios.Human(host);
        var body = await Replying(host, human, ct);
        if (IsTogether(slug))
        {
            return await Together(host, slug, scenario, human, ct);
        }

        // why: a waiting message carries the database's own time, which no golden can pin
        if (HasWaiting(slug, scenario))
        {
            await Queue(host, ct);
        }

        return slug == Proof ? await Proved(host, human, ct) : await Written(host, slug, scenario, body, ct);
    }

    private static async Task<string> Written(GoldenHost host, string slug, string scenario, string body, CancellationToken ct)
    {
        var human = ItemScenarios.Human(host);
        if (slug == Cancel)
        {
            return (await host.Http.Ask(Post("/sindri/agents/wake/cancel", $$"""{"requestId":"{{ReplyId}}"}""", human))).Body;
        }

        if (slug == Read)
        {
            // only the reply or the seat: the rest of the card is not what these goldens pin
            using var read = JsonDocument.Parse((await host.Http.Ask(Get($"/sindri/board-cards/{_card.Value}", human))).Body);
            return read.RootElement.GetProperty(string.Equals(scenario, "agent", StringComparison.Ordinal) ? "agent" : "reply").GetRawText();
        }

        if (scenario == "queued")
        {
            body = body[..^1] + ""","accepts":["queued"]}""";
        }

        var sent = (await host.Http.Ask(Post($"/sindri/boards/cards/{_card.Value}/reply", body, human))).Body;
        if (slug == Reply)
        {
            return sent;
        }

        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Post($"/sindri/boards/cards/{_card.Value}/reply/release", $$"""{"replyId":"{{ReplyId}}"}""", human))).Body;
    }

    private static bool HasWaiting(string slug, string scenario) => (slug == Read && scenario != "agent") || slug == Cancel || scenario == "queued";

    private static bool IsTogether(string slug) => string.Equals(slug, Ended, StringComparison.Ordinal) || string.Equals(slug, Back, StringComparison.Ordinal);

    // the card's agent and one without a card, whose terminals close at the same moment
    private static async Task<string> Together(GoldenHost host, string slug, string scenario, (string Name, string Value)[] human, CancellationToken ct)
    {
        var other = LaunchId.From("LCH-" + new string('0', 31) + "8");
        await LaunchScenarios.Started(host, other, await ItemScenarios.Create(host, "Another agent", "demo"), ViewerOutcomeKind.Skipped, ct, session: "0a1b2c3d-0000-4000-8000-000000000002");
        foreach (var launch in string.Equals(scenario, "none", StringComparison.Ordinal) ? [] : new[] { _launch, other })
        {
            await ViewScenarios.Append(host, EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, ExitCode: 0) { TerminalClosed = true }, "session.ended:" + launch.Value, ct);
        }

        await ViewScenarios.CatchUp(host, ct);
        var line = (await host.Http.Ask(Get("/sindri/agents/ended-together", human))).Body;
        if (string.Equals(slug, Ended, StringComparison.Ordinal))
        {
            return line;
        }

        using var read = JsonDocument.Parse(line);
        return (await host.Http.Ask(Post("/sindri/agents/bring-back", $$"""{"at":{{read.RootElement.GetProperty("at").GetRawText()}}}""", human))).Body;
    }

    // the proof a job would write, with no worktree to read the card's commit from
    private static async Task<string> Proved(GoldenHost host, (string Name, string Value)[] human, CancellationToken ct)
    {
        var store = host.App.Services.GetRequiredService<IProofStore>();
        var check = FrozenProofCheck.Of(_card, """{"viewports":["desktop"],"steps":[{"action":"goto","target":"/","expectedState":{"kind":"testid-visible","testId":"save"}},{"action":"click","target":"save","expectedState":{"kind":"text-visible","text":"Saved"}}]}""", KnownInstants.Epoch, "agent");
        Assert.True((await store.Freeze(check, ct)).IsSuccess);
        ProofRun[] runs = [new(ProofSide.Old, 1, ProofAnswer.Failed, "step 2 (click, desktop) did not show what the check expects"), new(ProofSide.New, 1, ProofAnswer.Passed, Reason: null)];
        var proof = new FixProof(_card, check.Hash, new string('a', 40), new string('b', 40), KnownInstants.Epoch, ProofVerdict.CantTell, "The check needs 3 runs on each commit", runs, [ProofSide.Old]) { Steps = ProofWords.Of(check.Script), OldNamedBy = "session:cli" };
        Assert.True((await store.Begin(_card, KnownInstants.Epoch, ct)).IsSuccess);
        Assert.True((await store.Add(proof, new Dictionary<ProofSide, ReadOnlyMemory<byte>> { [ProofSide.Old] = new byte[] { 1 } }, ct)).IsSuccess);
        Assert.Contains("AQ==", (await host.Http.Ask(Get($"/sindri/board-cards/{_card.Value}/proof/old", human))).Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Http.Ask(Get($"/sindri/board-cards/{_card.Value}/proof/other", human))).Status);
        return (await host.Http.Ask(Get($"/sindri/board-cards/{_card.Value}/proof", human))).Body;
    }

    // the message of 'ReplyId' already waits in the card's queue; nothing queues a new one yet
    private static async Task Queue(GoldenHost host, CancellationToken ct)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData("go on"u8));
        var added = await host.App.Services.GetRequiredService<ICardWakes>().Add(new NewCardWake(_card, ReplyId, hash, "go on", "owner"), ct);
        Assert.True(added.IsSuccess);
    }

    // a card linked to a running agent, and the body that replies to it as a page that just read it would
    internal static async Task<string> Replying(GoldenHost host, (string Name, string Value)[] human, CancellationToken ct)
    {
        var item = await ItemScenarios.Create(host, "Answer from the card", "demo");
        await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(_card, _board, DefaultBoard.Columns[0], "Answer me", IssueKey: null, PrimaryPr: null), "board.card.added:" + _card.Value, ct);
        var link = new BoardCardLinked(_card, BoardCardLinkKind.Session, "claude-code/" + LaunchSessionName.For(_launch), From: null);
        await ViewScenarios.Append(host, EventTypes.BoardCardLinked, link, "board.card.linked:" + _card.Value, ct);
        await LaunchScenarios.Started(host, _launch, item, ViewerOutcomeKind.Skipped, ct);
        await ViewScenarios.CatchUp(host, ct);

        using var card = JsonDocument.Parse((await host.Http.Ask(Get($"/sindri/board-cards/{_card.Value}", human))).Body);
        var version = card.RootElement.GetProperty("card").GetProperty("version").GetInt64();
        var target = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("terminal|launch:" + _launch.Value + "|0")));   // the token CardReplyTargets gives a terminal
        return string.Create(CultureInfo.InvariantCulture, $$"""{"replyId":"{{ReplyId}}","text":"go on","expectedVersion":{{version}},"expectedTarget":"{{target}}"}""");
    }

    internal sealed class OpenTerminal(CardReplySend sends) : ICardReplyTerminal
    {
        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TerminalInput.Ready);

        public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(sends);
    }
}
