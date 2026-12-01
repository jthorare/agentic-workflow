using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Meta.Core.Messages;

namespace Aw.Meta.Core.Merge;

/// <summary>Reads a reviewer's OK and a lane's ready counts out of the inbox, and decides whether a sha is the head.</summary>
public static partial class ReviewProof
{
    /// <summary>Collects the review facts for <paramref name="pr"/>.</summary>
    /// <param name="messages">Every inbound message, oldest first.</param>
    /// <param name="pr">The pull request number.</param>
    /// <param name="countsMode">Whether the team's review.mode is "counts": the sender of the first ready then owns the pull request's readies (#3854).</param>
    /// <param name="reviewer">The reviewer lane: its session name ("team-lane") and the sender address of its running session (null when none was found).</param>
    /// <param name="qa">The team's qa lane (review.qaLane), whose standing hold also stops the review path; null when the team has none.</param>
    /// <returns>The reviewer's standing OK (with its qa line) and the newest ready message that counts, with its counts.</returns>
    public static ReviewFacts Collect(IReadOnlyList<InboxMessage> messages, int pr, bool countsMode, LaneRef reviewer, LaneRef? qa = null)
    {
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(reviewer);

        // Replay the reviewer's lines in order: an OK sets the standing OK and lifts a hold, a HOLD clears the OK and stands as
        // the hold. A later message that names neither keeps whatever stands, so a reviewer's unrelated message never voids an OK.
        var standing = Standing.None;
        foreach (var message in messages.Where(m => m.IsFromLane(reviewer.Name, reviewer.Address, StringComparison.Ordinal)))
        {
            standing = Replay(message.Body, pr, standing);
        }

        var qaStanding = QaStanding.None;
        if (qa is not null)
        {
            foreach (var message in messages.Where(m => m.IsFromLane(qa.Name, qa.Address, StringComparison.Ordinal)))
            {
                qaStanding = ReplayQa(message.Body, pr, qaStanding);
            }
        }

        var (ready, owner, ignored) = PickReady(messages, pr, countsMode);
        return new ReviewFacts
        {
            Reviewer = reviewer.Name,
            CountsMode = countsMode,
            ReadyOwner = owner,
            IgnoredReadyFrom = ignored?.FromName,
            IgnoredReadySha = ignored is null ? null : ReadySha(ignored.Body),
            OkSha = standing.Ok,
            Hold = standing.Hold,
            QaLane = qa?.Name,
            QaHold = qaStanding.Hold,
            QaPassedShas = qaStanding.Passed,
            QaNotYet = standing.Qa.NotYet,
            QaSha = standing.Qa.Sha,
            ReadySha = ready is null ? null : ReadySha(ready.Body),
            Counts = ready is null ? [] : Counts(ready.Body),
            BuildOnly = ready is not null && IsBuildOnly(ready.Body),
        };
    }

    // The ready that counts. A ready marked not-owner (`aw-meta inbox-dismiss <id> --not-owner`) is dropped first, in every mode:
    // it was meant for another pull request, so it never owns and is no proof; with every ready marked there is no ready. Outside
    // counts mode, or when the first ready has no sender name, the newest ready counts. In counts mode the sender of the first
    // ready owns the pull request's readies: the newest ready from that sender, by name or from the socket of that first ready
    // (or from a sender with no name) counts, and the newest ready from another sender is reported as ignored when it came after
    // the one that counts. The first ready owns whether or not it was dismissed or deferred: meta dismisses readies as routine
    // bookkeeping ("seen; holding for qa"), so a dismissal says nothing about who owns (#4608). The mark is read from the stored
    // messages: a dismissed message stays in the store with its resolution.
    private static (InboxMessage? Ready, string? Owner, InboxMessage? Ignored) PickReady(IReadOnlyList<InboxMessage> messages, int pr, bool countsMode)
    {
        var readies = messages.Where(m => m.Class is { Kind: MessageKind.Ready } c && c.Pr == pr && m.Resolution is not { NotOwner: true }).ToList();
        var first = countsMode ? readies.FirstOrDefault() : null;
        if (first is not { FromName.Length: > 0 })
        {
            return (readies.LastOrDefault(), null, null);
        }

        var owner = first.FromName;

        // The owner is its name or the socket of its first ready (#4607): a recycled lane sends under its digest prompt from the
        // same socket. A ready with no sender name always counts.
        bool IsOwners(InboxMessage m) => m.FromName.Length == 0 || m.IsFromLane(owner, first.From, StringComparison.OrdinalIgnoreCase);
        var counted = readies.FindLastIndex(IsOwners);
        var other = readies.FindLastIndex(m => !IsOwners(m));
        return (readies[counted], owner, other > counted ? readies[other] : null);
    }

    private readonly record struct Qa(bool NotYet, string? Sha)
    {
        public static Qa None => default;
    }

    // What the reviewer's lines leave standing for the pull request: an OK with its qa line, or a HOLD line, or neither.
    private readonly record struct Standing(string? Ok, Qa Qa, string? Hold)
    {
        public static Standing None => default;
    }

    // One reviewer message, line by line: "OK #pr at sha" (with the qa line right after it) or "HOLD #pr". A STATUS: or ACTION: tag
    // on the first line is read past (#2651).
    private static Standing Replay(string body, int pr, Standing standing)
    {
        var lines = body.Split('\n');
        lines[0] = NoticeRule.StripTag(lines[0].Trim());
        try
        {
            for (var i = 0; i < lines.Length; i++)
            {
                var ok = OkLine.Match(lines[i]);
                if (ok.Success && SamePr(ok, pr))
                {
                    standing = new Standing(ok.Groups["sha"].Value, i + 1 < lines.Length ? QaOf(lines[i + 1]) : Qa.None, Hold: null);
                }
                else if (HoldLine.Match(lines[i]) is { Success: true } hold && SamePr(hold, pr))
                {
                    standing = new Standing(Ok: null, Qa.None, lines[i].Trim());
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return standing;
        }

        return standing;
    }

    // What the qa lane's lines leave standing: a hold line and the shas of the "qa passed" and "OK #pr at sha" lines that came after it.
    private readonly record struct QaStanding(string? Hold, IReadOnlyList<string> Passed)
    {
        public static QaStanding None => new(Hold: null, []);
    }

    // One qa message, line by line: "qa holds #pr" or "HOLD #pr" sets the hold and forgets earlier passes; "OK #pr at sha" and
    // "qa passed sha" (no pr on the line) are kept while a hold stands, and the check lifts the hold only when one names the head (#4795).
    private static QaStanding ReplayQa(string body, int pr, QaStanding standing)
    {
        var lines = body.Split('\n');
        lines[0] = NoticeRule.StripTag(lines[0].Trim());
        try
        {
            foreach (var line in lines)
            {
                standing = QaLineStep(line, pr, standing);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return standing;
        }

        return standing;
    }

    private static QaStanding QaLineStep(string line, int pr, QaStanding standing)
    {
        if ((QaHoldLine.Match(line) is { Success: true } hold && SamePr(hold, pr)) || (HoldLine.Match(line) is { Success: true } plain && SamePr(plain, pr)))
        {
            return new QaStanding(line.Trim(), []);
        }

        return standing.Hold is not null && PassSha(line, pr) is { } sha ? standing with { Passed = [.. standing.Passed, sha] } : standing;
    }

    // The sha a qa line passes: "OK #pr at sha" for this pull request, or "qa passed sha" ("qa passed #pr at sha" for this pull
    // request, the form the qa lane sends meta, #4797); null for any other line.
    private static string? PassSha(string line, int pr) =>
        OkLine.Match(line) is { Success: true } ok ? (SamePr(ok, pr) ? ok.Groups["sha"].Value : null)
            : QaLine.Match(line) is { Success: true } passed && passed.Groups["sha"].Success && (!passed.Groups["pr"].Success || SamePr(passed, pr)) ? passed.Groups["sha"].Value
            : null;

    private static bool SamePr(Match match, int pr) =>
        int.TryParse(match.Groups["pr"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n == pr;

    private static Qa QaOf(string line)
    {
        var qa = QaLine.Match(line);
        return !qa.Success ? Qa.None : qa.Groups["sha"].Success ? new Qa(NotYet: false, qa.Groups["sha"].Value) : new Qa(NotYet: true, Sha: null);
    }

    /// <summary>Finds the sha on the first line of a ready message, read past a STATUS: or ACTION: tag.</summary>
    /// <param name="body">The message text.</param>
    /// <returns>The sha, or null when the first line has none.</returns>
    public static string? ReadySha(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        try
        {
            var match = ReadyLine.Match(NoticeRule.StripTag(body.Trim()));
            return match.Success ? match.Groups["sha"].Value : null;
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>Finds every "N passed, M skipped, K failed" line of a message body.</summary>
    /// <param name="body">The message text.</param>
    /// <returns>One entry per line.</returns>
    public static IReadOnlyList<CountLine> Counts(string body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var lines = new List<CountLine>();
        try
        {
            foreach (Match match in CountPattern.Matches(body))
            {
                if (int.TryParse(match.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var passed)
                    && int.TryParse(match.Groups["s"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var skipped)
                    && int.TryParse(match.Groups["f"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var failed))
                {
                    lines.Add(new CountLine(passed, skipped, failed));
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return [];
        }

        return lines;
    }

    // The build-only marker: a line that is exactly "0 passed, 0 skipped, 0 failed (build only)" once trimmed, in any case. The
    // lane built and ran no test. "(build only)" next to other words is not the marker (#3840).
    internal const string BuildOnlyLine = "0 passed, 0 skipped, 0 failed (build only)";

    private static bool IsBuildOnly(string body) =>
        body.Split('\n').Any(line => string.Equals(line.Trim(), BuildOnlyLine, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether <paramref name="sha"/> (7 to 40 hex characters) names <paramref name="head"/>.</summary>
    /// <param name="sha">The sha a message names.</param>
    /// <param name="head">The pull request's head.</param>
    /// <returns>True when the head starts with the sha, in any case.</returns>
    public static bool IsHead(string? sha, string head) =>
        sha is { Length: >= 7 } && head is not null && head.StartsWith(sha, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\A[ \t]*OK #(?<pr>[0-9]+) at (?<sha>[0-9a-f]{7,40})(?![0-9A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex OkLine { get; }

    [GeneratedRegex(@"\A[ \t]*HOLD #(?<pr>[0-9]+)(?![0-9A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex HoldLine { get; }

    [GeneratedRegex(@"\A[ \t]*qa holds #(?<pr>[0-9]+)(?![0-9A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex QaHoldLine { get; }

    [GeneratedRegex(@"\A[ \t]*qa (?:not yet|passed (?:#(?<pr>[0-9]+) at )?(?<sha>[0-9a-f]{7,40}))(?![0-9A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex QaLine { get; }

    [GeneratedRegex(@"\Aready #[0-9]+ (?:`(?<sha>[0-9a-f]{7,40})`|(?<sha>[0-9a-f]{7,40})(?!`))(?![0-9A-Za-z])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex ReadyLine { get; }

    [GeneratedRegex(@"(?<![0-9])(?<p>[0-9]+) passed, (?<s>[0-9]+) skipped, (?<f>[0-9]+) failed\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex CountPattern { get; }
}
