using System.Globalization;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Made-up answers of Sindri for a card's page.</summary>
internal static class PhoneCardFixtures
{
    /// <summary>The agent waits in its terminal, and two replies went to it before.</summary>
    internal const string Terminal = """{"card":{"version":1},"replies":[{"caller":"human:app","text":"Keep the old bucket as the fallback.","at":"2026-01-02T10:41:00Z"},{"caller":"human:app","text":"Start with the export job.","at":"2026-01-01T09:05:00Z"}],"reply":{"availability":"ready","route":"terminal","target":"t1","lastMessage":"The export now retries when the bucket is slow.\nThree tries, 2 s apart. Should the third failure page somebody?"}}""";

    /// <summary>Everything is long.</summary>
    internal const string Long = """{"card":{"version":1},"replies":[{"caller":"session:claude-code/a-very-long-session-name-that-does-not-stop","text":"Read https://example.com/a/very/long/address/that/has/no/space/in/it/and/goes/on/and/on/until/it/has/to/break before you change the importer, and keep the old column until every reader is moved. Tell me when the last one is.","at":"2026-01-02T10:41:00Z"}],"reply":{"availability":"ready","route":"terminal","target":"t1","lastMessage":"I moved the importer to the new column and left the old one in place. Four readers are left: the nightly report, the export to the warehouse, the support page and the invoice mail.\n\nThe nightly report joins on the old column in two places, and one of them is a view that another team owns. I can write the new view next to it and leave theirs alone, or ask them first. The other three are small.\n\nWhich one do you want?"}}""";

    /// <summary>Nobody knows whether the last reply arrived.</summary>
    internal const string Uncertain = """{"card":{"version":1},"replies":[],"reply":{"availability":"uncertain","pendingReplyId":"6f1c1e0e-0000-4000-8000-000000000001","reason":"Reply may not have been submitted."}}""";

    /// <summary>Two replies wait until the agent runs again.</summary>
    internal const string Waiting = """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"No agent of this card is running.","waiting":[{"replyId":"w1","note":"Waiting, no agent runs. You can take the message back."},{"replyId":"w2","note":"Not sent after 5 tries: the agent's terminal took no input. Take it back and send it again."}]}}""";

    /// <summary>A reply waits although the agent takes the next one.</summary>
    internal const string WaitingReady = """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"terminal","target":"t1","waiting":[{"replyId":"w1","note":"Your message is waiting and goes in when the agent takes it."}]}}""";

    /// <summary>Replies from the computer and from a session wait, one of them longer than Sindri tells.</summary>
    internal const string WaitingOthers = """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"No agent of this card is running.","waiting":[{"replyId":"w1","note":"Waiting, no agent runs. You can take the message back.","text":"Run every test of the order export again and tell me which of them are still slow","from":"owner"},{"replyId":"w2","note":"Waiting, no agent runs. You can take the message back.","text":"Rebase on main first","from":"owner"},{"replyId":"w3","note":"Waiting, no agent runs.","text":"Then fix the red check","from":"session:claude-code/a-very-long-session-name-that-does-not-stop"}]}}""";

    /// <summary>No agent runs, but one can be resumed.</summary>
    internal const string CanWait = """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"No agent of this card is running.","canWait":true,"target":"t1"}}""";

    /// <summary>Sindri took a reply back.</summary>
    internal const string Cancelled = """{"requestId":"w1","outcome":"cancelled"}""";

    /// <summary>Takes the first waiting reply back that can be.</summary>
    /// <param name="talk">The talk of a card with waiting replies.</param>
    internal static void TakeBackFirst(CardTalk talk) => talk.Waiting.First(static w => w.CanTakeBack).TakeBack.Execute(parameter: null);

    /// <summary>Adds the card's pages to the screens.</summary>
    /// <param name="opened">Opens a card with what Sindri says about its replies.</param>
    /// <param name="all">The screens so far.</param>
    /// <returns>The same screens.</returns>
    internal static Dictionary<string, Func<object>> Screens(Func<string, string, Action<CardTalk>?, HomeViewModel> opened, Dictionary<string, Func<object>> all)
    {
        all["6c-card"] = () => opened(Terminal, "card_1", null);
        all["6d-card-long"] = () => opened(Long, "card_3", null);
        all["6e-card-uncertain"] = () => opened(Uncertain, "card_1", static talk => talk.AskRelease.Execute(parameter: null));
        all["6f-card-question"] = () => opened(Question, "card_1", null);
        all["6g-card-no-agent"] = () => opened(NoAgent, "card_2", null);
        all["6h-card-refused"] = () => opened(Terminal, "card_1", SendRefused);
        all["6j-card-longest-title"] = () => opened(Long, "card_4", null);
        all["6k-card-reply-waits"] = () => opened(Waiting, "card_1", null);
        all["6l-card-reply-waits-ready"] = () => opened(WaitingReady, "card_1", null);
        all["6m-card-reply-kept"] = () => opened(Terminal, "card_1", Released);
        all["6n-card-reply-others"] = () => opened(WaitingOthers, "card_1", null);
        all["6o-card-reply-taken-back"] = () => opened(WaitingOthers, "card_1", TakeBackFirst);
        all["6p-card-reply-can-wait"] = () => opened(CanWait, "card_1", null);
        return PhoneSeatFixtures.Screens(opened, all);
    }

    /// <summary>A released reply stands below the box, which holds what was typed since.</summary>
    /// <param name="talk">The talk of a card whose agent waits in its terminal.</param>
    internal static void Released(CardTalk talk)
    {
        talk.Draft = "And tell me when it is done";
        talk.Keep("Run every test of the order export again and tell me which of them are still slow");
    }

    /// <summary>The run asks a question.</summary>
    internal const string Question = """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"question","target":"q1","question":"The migration drops a column that two reports still read. Go on?","choices":["Go on","Stop"]}}""";

    /// <summary>No agent works on the card.</summary>
    internal const string NoAgent = """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"No agent of this card is running."}}""";

    /// <summary>Sindri didn't take a reply.</summary>
    internal const string Refusal = """{"type":"about:blank","title":"SND-CLI-003","status":400,"detail":"stale_target: where this reply goes has changed; nothing was sent (fix: read the card again)"}""";

    /// <summary>Sends a reply, which the fixtures' Sindri refuses.</summary>
    /// <param name="talk">The talk of a card whose agent waits in its terminal.</param>
    internal static void SendRefused(CardTalk talk)
    {
        talk.Draft = "Yes, retry three times and then give up";
        talk.Send.Execute(parameter: null);
    }

    // why: twelve of them in the card, so the notes are far past what shows at first
    private const string Step = """\n\nThen move one reader at a time, run its report on both columns, compare the two results row by row and write down every difference with its cause before the next one starts.\n\nAsk the owner of the report when a difference has no cause.""";
    private const string Steps = Step + Step + Step + Step;

    /// <summary>A card with a title of several lines.</summary>
    internal const string LongCard = """{"card":{"id":"card_3","column":"In Progress","title":"Move every reader of the customer table to the new address column, then drop the old one without stopping the nightly importer","issueKey":"acme/warehouse-reports#1204","primaryPr":"acme/warehouse-reports#1210","notes":"Keep the old column until every reader is moved.""" + Steps + Steps + Steps + """\n\nOpen: the nightly report joins on it in two places, one of them a view of another team. See https://example.com/a/very/long/address/that/has/no/space/in/it/and/goes/on/until/it/has/to/break","version":1},"latestRun":{"runId":"build@1:2","workflow":"build","status":"running","launchSession":"claude-code/snd-2","currentStepTitle":"Move the readers and check each report against last night's numbers","completedSteps":2,"totalSteps":5}}""";

    /// <summary>A card with a title as long as Linear takes: 255 characters.</summary>
    internal const string LongestTitle = """{"card":{"id":"card_4","column":"In Progress","title":"Check every report that reads the old address column against last night's numbers, write down each difference with its cause, and ask the team that owns the view before anything in it changes, because the invoice mail and the support page read it every mo","version":1}}""";

    /// <summary>The first card has an agent.</summary>
    /// <param name="card">The card.</param>
    /// <returns>Its run as a part of the card's JSON, or nothing.</returns>
    internal static string RunOf(string card) => string.Equals(card, "card_1", StringComparison.Ordinal)
        ? """ "latestRun":{"runId":"build@1:1","workflow":"build","status":"running","launchSession":"claude-code/snd-1","currentStepTitle":"Write the retry","completedSteps":1,"totalSteps":4},"""
        : string.Empty;

    /// <summary>The Boards tab with its list of pull requests left behind open.</summary>
    /// <param name="home">A connected home.</param>
    /// <returns>The same home.</returns>
    internal static HomeViewModel LeftBehind(HomeViewModel home)
    {
        // why: the sample board has one pull request left behind
        ((BoardsViewModel)home.Pages[0].Model).LeftBehind!.Open.Execute(parameter: null);
        return home;
    }

    // why: times are taken from now, so the frame shows a fresh figure with a reset still to come
    internal static string Limits(DateTimeOffset now) =>
        $$$"""{"providers":[{"provider":"codex","state":"ok","observedAt":"{{{now.AddMinutes(-5):O}}}","windows":[{"name":"5h","usedPct":41,"resetsAt":"{{{now.AddHours(2):O}}}"},{"name":"weekly","usedPct":12,"resetsAt":"{{{now.AddDays(3):O}}}"}]}]}""";

    // only the board's answer holds these cards, so every other answer stays as it is
    internal static string Saved(string answer, bool family, bool details)
    {
        const string Card = "\"card\":{\"id\":\"card_1\",";
        answer = details ? Detailed(answer) : answer;
        return family
            ? answer.Replace("{" + Card, "{\"partOf\":\"AW-400\",\"subtasks\":{\"done\":2,\"total\":5,\"children\":[]}," + Card, StringComparison.Ordinal)
            : answer;
    }

    // Every way a card says its priority and its due date, against the day of the sample's clock: the board's four cards, four more, and a done one.
    private static string Detailed(string answer)
    {
        var today = DateOnly.FromDateTime(new StillClock().GetUtcNow().UtcDateTime);
        var yesterday = Day(today.AddDays(-1));
        answer = With(answer, "card_1", $"\"handsOff\":true,\"priority\":\"Urgent\",\"due\":\"{yesterday}\",\"labels\":\"backend, needs a second look before release, export, flaky, docs\",");
        answer = With(answer, "card_2", $"\"priority\":\"High\",\"due\":\"{Day(today)}\",");
        answer = With(answer, "card_3", $"\"priority\":\"Medium\",\"due\":\"{Day(today.AddYears(1).AddDays(14))}\",");
        answer = With(answer, "card_4", "\"priority\":\"Low\",");
        string[] more =
        [
            Extra("card_5", "In Progress", "Send the invoice mail from the new address column", "\"priority\":\"High priority\",\"due\":\"due yesterday\""),
            Extra("card_6", "In Progress", "Answer the support page's question about old exports", "\"priority\":\"priority: high\",\"due\":\"due today\""),
            Extra("card_7", "In Progress", "Write the runbook for a slow bucket", "\"priority\":\"High-priority\""),
            Extra("card_8", "In Progress", "Tidy the names of the nightly jobs", "\"priority\":\"priority: none\""),
            Extra("card_9", "Done", "Stop the nightly importer from reading twice", $"\"handsOff\":true,\"priority\":\"Urgent\",\"due\":\"{yesterday}\""),
        ];
        return answer
            .Replace("\"In Review\"]", "\"In Review\",\"Done\"]", StringComparison.Ordinal)
            .Replace("],\"prOnly\":[]", "," + string.Join(',', more) + "],\"prOnly\":[]", StringComparison.Ordinal);
    }

    private static string With(string answer, string card, string saved)
    {
        var start = $"\"card\":{{\"id\":\"{card}\",";
        return answer.Replace(start, start + saved, StringComparison.Ordinal);
    }

    private static string Extra(string id, string column, string title, string saved) =>
        $$$"""{"card":{"id":"{{{id}}}","column":"{{{column}}}","title":"{{{title}}}","version":1,{{{saved}}}}}""";

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
