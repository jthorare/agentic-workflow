using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Made-up answers of Sindri for a card's page whose card has a seat: one card per state of the seat.</summary>
internal static class PhoneSeatFixtures
{
    /// <summary>Sindri woke the card's agent with a text.</summary>
    internal const string Woke = """{"requestId":"w9","card":"card_2","outcome":"resumed","generation":5,"occupant":"mate","conversation":"same"}""";

    private const string NoReply = """{"availability":"unavailable","reason":"No agent of this card is running."}""";

    private const string Question = """{"availability":"ready","route":"question","target":"q1","question":"The migration drops a column that two reports still read. Go on?","choices":["Go on","Stop"]}""";

    private const string Waits = ""","queued":2,"waiting":[{"requestId":"w1","text":"Rebase on main first and tell me which of the export tests are still slow after it","source":"owner","at":"2026-01-02T10:41:00Z"},{"requestId":"w2","text":"Then fix the red check","source":"phone","at":"2026-01-02T10:43:00Z"}]""";

    private const string Chats = ""","session":"claude-code/snd-L7","queued":1,"waiting":[{"requestId":"w1","text":"Then fix the red check","source":"phone","at":"2026-01-01T08:41:00Z","note":"Written for an agent that no longer runs, so it is not sent to this one. Take it back, or send it again."}]""";

    /// <summary>The running agent of the card "7e-card-mate-chat", as Sindri lists it.</summary>
    internal const string Listed = """{"sessions":[{"ref":"claude-code/s7","provider":"claude-code","providerLabel":"Claude Code","id":"s7","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":"sindri","attachedClients":0,"terminal":null,"session":"snd-L7","pane":null,"socket":null},"lane":null,"launchId":"L7","startedAt":"2026-01-01T08:00:00Z","since":"2026-01-01T08:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":null,"pid":null}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T09:30:00Z"}""";

    private const string Asks = ""","question":{"id":"q1","choices":["Go on","Stop"]}""";

    private const string Unreachable = ""","refusal":{"code":"SND-WAKE-001","detail":"The card already has an agent that Sindri can't type into","fix":"look at its terminal"}""";

    // Each name with its seat: route, state, occupant, whether the old conversation can go on, and what else the seat says.
    private static readonly (string Name, string Route, string State, string Occupant, bool Resumable, string More)[] _seats =
    [
        ("6q-card-mate-none", "wake", "none", "none", false, string.Empty),
        ("6r-card-mate-ended", "wake", "ended", "mate", true, string.Empty),
        ("6s-card-mate-starting", "wake", "starting", "mate", true, string.Empty),
        ("6t-card-mate-working", "wake", "working", "mate", true, Waits),
        ("6u-card-mate-idle", "wake", "idle", "mate", true, string.Empty),
        ("6v-card-mate-asking", "wake", "asking", "none", true, Asks),
        ("6w-card-mate-reconnecting", "wake", "reconnecting", "step", true, Recovery("reconnecting", "null")),
        ("6x-card-mate-continuing", "wake", "continuing", "step", true, Recovery("continuing", "\"same\"")),
        ("6y-card-mate-continuing-new", "wake", "continuing", "step", false, Recovery("continuing", "\"new\"")),
        ("6z-card-mate-paused", "wake", "paused", "step", true, Recovery("failed", "null")),
        ("7a-card-mate-closed", "none", "working", "step", false, Unreachable),
        ("7b-card-mate-unknown", "wake", "dreaming", "mate", false, string.Empty),
        ("7e-card-mate-chat", "wake", "working", "mate", true, Chats),
    ];

    /// <summary>Adds the pages of the cards with a seat to the screens.</summary>
    /// <param name="opened">Opens a card with what Sindri says about its replies.</param>
    /// <param name="all">The screens so far.</param>
    /// <returns>The same screens.</returns>
    internal static Dictionary<string, Func<object>> Screens(Func<string, string, Action<CardTalk>?, HomeViewModel> opened, Dictionary<string, Func<object>> all)
    {
        foreach (var (name, route, state, occupant, resumable, more) in _seats)
        {
            var asks = string.Equals(state, "asking", StringComparison.Ordinal);
            all[name] = () => opened(Card(asks ? Question : NoReply, Seat(route, state, occupant, resumable, more)), "card_2", null);
        }

        all["7c-card-mate-typed"] = () => opened(Card(NoReply, Seat("wake", "ended", "mate", resumable: true, string.Empty)), "card_2", static talk => talk.Draft = "Fix the red check, then tell me what the nightly importer still reads from the old column");
        all["7d-card-mate-woken"] = () => opened(Card(NoReply, Seat("wake", "ended", "mate", resumable: true, string.Empty)), "card_2", Send);
        return all;
    }

    private static void Send(CardTalk talk)
    {
        talk.Draft = "Fix the red check";
        talk.Send.Execute(parameter: null);
    }

    private static string Card(string reply, string seat) => $$"""{"card":{"version":1},"replies":[],"reply":{{reply}},"agent":{{seat}}}""";

    private static string Seat(string route, string state, string occupant, bool resumable, string more) =>
        $$"""{"generation":4,"occupant":"{{occupant}}","state":"{{state}}","route":"{{route}}","resumable":{{(resumable ? "true" : "false")}},"queued":0,"waiting":[]{{more}}}""";

    private static string Recovery(string state, string conversation) =>
        $$""","recovery":{"state":"{{state}}","try":1,"tries":2,"conversation":{{conversation}},"since":"2026-01-02T10:40:00Z","nextAt":null,"reason":"Sindri restarted.","check":null}""";
}
