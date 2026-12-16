using System.Globalization;
using Aw.Meta.Core.Delegations;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Messages;

namespace Aw.Meta.Core.Obligations;

/// <summary>Derives the open obligations from the recorded facts. Nothing is stored: sending a message closes the obligation it answers. A new lane map version and a merge owe the lanes nothing: they read both from the board (aw-meta board-line).</summary>
public static class ObligationEvaluator
{
    /// <summary>Evaluates the open set.</summary>
    /// <param name="facts">The recorded facts.</param>
    /// <returns>The open obligations: replies in arrival order, then owner relay, owed delegations, idle-lane nudges, watch and the meta lane's own recycle.</returns>
    public static IReadOnlyList<Obligation> Evaluate(ObligationFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var open = new List<Obligation>();
        open.AddRange(Replies(facts));
        open.AddRange(Relays(facts));
        open.AddRange(Delegations(facts));
        open.AddRange(Nudges(facts));
        open.AddRange(Rearm(facts));
        open.AddRange(Recycle(facts));
        return open;
    }

    private static IEnumerable<Obligation> Replies(ObligationFacts facts) =>
        facts.Messages
            .Where(m => !IsSetAside(m, facts.Now) && !NoticeRule.IsNotice(m.Body) && !facts.Outbound.Any(o => o.At > m.At && Recipient.Matches(o.To, m.FromName, m.From)))
            .OrderBy(m => m.At)
            .Select(Reply);

    private static bool IsSetAside(InboxMessage message, DateTimeOffset now) => message.Resolution switch
    {
        { Kind: MessageResolutionKind.Dismissed } => true,
        { Kind: MessageResolutionKind.Deferred, Until: { } until } => until > now,
        _ => false,
    };

    private static Obligation Reply(InboxMessage message)
    {
        var who = message.FromName.Length > 0 ? message.FromName : message.From;
        var body = MessagePreview.Of(message.Body);
        var id = message.Id.Value;
        var send = LaneSendCommand(id) is { } lane ? $"aw-meta lane-send --lane {lane} --text \"<reply>\"" : $"SendMessage to {who}";
        return new Obligation(
            ObligationKind.Reply,
            id,
            $"reply to {who} ({id}): {body}",
            $"{send}; or aw-meta inbox-dismiss {id} --reason \"<why>\"; or aw-meta inbox-defer {id} --reason \"<why>\" --until +30m");
    }

    // A reply a non-Claude lane left through lane-reply has the id "lane:<lane>:<n>"; it is answered with lane-send, not SendMessage.
    private static string? LaneSendCommand(string id)
    {
        const string prefix = "lane:";
        var end = id.LastIndexOf(':');
        return id.StartsWith(prefix, StringComparison.Ordinal) && end > prefix.Length ? id[prefix.Length..end] : null;
    }

    private static IEnumerable<Obligation> Relays(ObligationFacts facts) =>
        facts.Answers
            .Where(a => !facts.Outbound.Any(o =>
                o.At >= a.AnsweredAt
                && Recipient.Matches(o.To, a.AskedBy)
                && Recipient.Contains(o.Message, string.Create(CultureInfo.InvariantCulture, $"OWNER ANSWER q{a.Question}"))))
            .Select(a => new Obligation(
                ObligationKind.RelayOwner,
                string.Create(CultureInfo.InvariantCulture, $"q{a.Question}"),
                string.Create(CultureInfo.InvariantCulture, $"owner answer q{a.Question} not relayed to {a.AskedBy}"),
                string.Create(CultureInfo.InvariantCulture, $"SendMessage \"OWNER ANSWER q{a.Question}: {a.Text}\" to {a.AskedBy}")));

    // A delegation stays owed until a send to the lane's session names its issue (lane-send records one for a non-Claude lane).
    private static IEnumerable<Obligation> Delegations(ObligationFacts facts) =>
        facts.Delegations
            .Where(d => !DelegationStates.IsSent(d, facts.Outbound, facts.Lanes))
            .Select(static d => new Obligation(
                ObligationKind.Delegate,
                d.Marker,
                $"delegation {d.Marker} not sent to {d.Session}: {d.Title}",
                DelegateSend(d)));

    // A nudge stays owed until any send to the lane since the watch reported it idle: its session name, or the session id the lane map holds (#4913).
    private static IEnumerable<Obligation> Nudges(ObligationFacts facts) =>
        facts.Nudges
            .Where(n => !facts.Outbound.Any(o => o.At >= n.At && IsTo(o, n.Session, facts.Lanes)))
            .Select(static n => new Obligation(
                ObligationKind.Nudge,
                n.Lane,
                string.Create(CultureInfo.InvariantCulture, $"lane {n.Lane} sat idle {n.Minutes}m: nudge it"),
                n.LaneSend
                    ? $"aw-meta lane-send --lane {n.Lane} --text {ShellQuote(IdleNudge.Text(n.Minutes))} (or your own text)"
                    : $"SendMessage to {n.Session} with this text (or your own):\n{IdleNudge.Text(n.Minutes)}"));

    private static bool IsTo(Outbound sent, string session, LaneMapState lanes) =>
        Recipient.Matches(sent.To, session)
        || lanes.Entries.Any(e => string.Equals(e.SessionName, session, StringComparison.OrdinalIgnoreCase) && Recipient.Matches(sent.To, e));

    private static string DelegateSend(Delegation delegation) =>
        delegation.Claude
            ? $"SendMessage to {delegation.Session} with this text:\n{delegation.Message}"
            : $"aw-meta lane-send --lane {delegation.Lane} --text {ShellQuote(delegation.Message)}";

    // One shell word in single quotes, a ' inside written as '\'' : $, backticks and " in a title stay literal when the line is pasted.
    internal static string ShellQuote(string text) => "'" + text.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>The rearm hint per provider (#2370): a Claude meta runs --until-event in the background (no window, no model turn until a real line), because --until-mail exits on its first
    /// poll whenever mail waits; a Codex or Cursor meta runs --until-mail in the foreground and rearms after each exit.</summary>
    internal const string WatchCommand = "Claude: aw-meta watch --until-event (run_in_background, ends on the first real line); Codex/Cursor: aw-meta watch --until-mail --for 29m in the foreground, rearm after each exit";

    // Level-triggered: the META RECYCLE watch line fires once per crossing, this stays open on every stop until the waiter is recorded.
    // The key carries no token count: the stop loop guard fingerprints Kind:Key, and a growing figure would never repeat.
    private static IEnumerable<Obligation> Recycle(ObligationFacts facts)
    {
        if (facts.MetaContext is { Verdict: ContextVerdict.Recycle } context && !facts.MetaWaiter)
        {
            yield return new Obligation(
                ObligationKind.RecycleSelf,
                "context",
                string.Create(CultureInfo.InvariantCulture, $"your context is {context.Compact()}, at or over the {context.Threshold / 1000}k recycle mark"),
                $"write a digest, then aw-meta lane-recycle {facts.MetaLane} --digest <abs path> --detach");
        }
    }

    private static IEnumerable<Obligation> Rearm(ObligationFacts facts)
    {
        if (facts.Heartbeat is { } beat && facts.Now - beat > facts.WatchInterval * 2)
        {
            yield return new Obligation(
                ObligationKind.RearmWatch,
                "watch",
                string.Create(CultureInfo.InvariantCulture, $"the watch last beat at {beat:HH:mm} UTC, over two intervals ago"),
                WatchCommand);
        }
        else if (facts.Heartbeat is null && Replies(facts).Count() is var waiting and > 0)
        {
            yield return new Obligation(
                ObligationKind.RearmWatch,
                "watch",
                string.Create(CultureInfo.InvariantCulture, $"no active coordinator consumer: watch last beat never, {waiting} waiting"),
                WatchCommand);
        }
    }
}
