using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The board writes that need something outside the ledger: a live agent terminal for a card reply, and the owner's Linear assignments for a board.</summary>
internal static class BoardWriteScenarios
{
    private const string Reply = "boards-cards-card-reply";
    private const string Release = "boards-cards-card-reply-release";
    private const string Assignee = "boards-board-assignee";
    private const string ReplyId = "11111111-1111-4111-8111-111111111111";

    private const string LinearYaml = ItemScenarios.ProfileYaml + "context:\n  sources:\n    linear: { token: \"env:LINEAR_KEY\", teams: [ENG] }\n";

    private static readonly BoardId _board = BoardId.From("brd-golden");
    private static readonly BoardCardId _card = BoardCardId.From("crd-golden");
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('0', 31) + "7");

    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } = [(Reply, "delivered"), (Release, "released"), (Assignee, "followed")];

    public static Task<GoldenHost> Start(string slug, CancellationToken ct)
    {
        if (slug == Assignee)
        {
            return GoldenHost.Start(temporary: true, ct, LinearYaml, extra: services => services.Replace(ServiceDescriptor.Singleton<ILinearAssignments>(new OneAssignment())));
        }

        // why: an uncertain first send is what leaves something to release
        var sends = slug == Release ? CardReplySend.Unknown : CardReplySend.Sent;
        return GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => services.Replace(ServiceDescriptor.Singleton<ICardReplyTerminal>(new OpenTerminal(sends))));
    }

    public static async Task<string> Answer(GoldenHost host, string slug, CancellationToken ct)
    {
        await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(_board, "Golden", DefaultBoard.Columns, Repo: null), "board.created:" + _board.Value, ct);
        var human = ItemScenarios.Human(host);
        if (slug == Assignee)
        {
            await ViewScenarios.CatchUp(host, ct);
            // why: the sync waits until the views fold its own events, and this host runs no projector
            var asked = host.Http.Ask(Post($"/sindri/boards/{_board.Value}/assignee", "{}", human));
            while (!asked.IsCompleted)
            {
                await ViewScenarios.CatchUp(host, ct);
                _ = await Task.WhenAny(asked, Task.Delay(TimeSpan.FromMilliseconds(20), ct));
            }

            return (await asked).Body;
        }

        var body = await Replying(host, human, ct);
        var sent = (await host.Http.Ask(Post($"/sindri/boards/cards/{_card.Value}/reply", body, human))).Body;
        if (slug == Reply)
        {
            return sent;
        }

        await ViewScenarios.CatchUp(host, ct);
        return (await host.Http.Ask(Post($"/sindri/boards/cards/{_card.Value}/reply/release", $$"""{"replyId":"{{ReplyId}}"}""", human))).Body;
    }

    // a card linked to a running agent, and the body that replies to it as a page that just read it would
    private static async Task<string> Replying(GoldenHost host, (string Name, string Value)[] human, CancellationToken ct)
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

    private sealed class OpenTerminal(CardReplySend sends) : ICardReplyTerminal
    {
        public ValueTask<bool> Ready(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(sends);
    }

    private sealed class OneAssignment : ILinearAssignments
    {
        public ValueTask<Result<LinearAssignmentSet>> Open(LinearSettings settings, CancellationToken cancellationToken)
        {
            var issue = new LinearAssignedIssue(ExternalId.From("issue-1"), "ENG-1", "Retry budget", "Todo", "unstarted");
            return ValueTask.FromResult(Results.Success(new LinearAssignmentSet(ExternalId.From("workspace-1"), ExternalId.From("viewer-1"), "acme", [issue])));
        }
    }
}
