namespace Aw.Meta.Core.Merge;

/// <summary>What the inbox says about a pull request when the team has a reviewer lane.</summary>
public sealed record ReviewFacts
{
    /// <summary>The reviewer lane's session name.</summary>
    public required string Reviewer { get; init; }

    /// <summary>The sha of the reviewer's standing "OK #pr at sha" line: the newest one not cleared by a later "HOLD #pr"; null when there is none.</summary>
    public string? OkSha { get; init; }

    /// <summary>The reviewer's standing "HOLD #pr" line: set when the newest of its OK and HOLD lines for the pull request is a HOLD; null otherwise.</summary>
    public string? Hold { get; init; }

    /// <summary>The qa lane's session name (review.qaLane); null when the team has none.</summary>
    public string? QaLane { get; init; }

    /// <summary>The qa lane's standing hold line for the pull request ("qa holds #pr" or "HOLD #pr"), lifted only by a later line from that lane at the head; null when none stands or there is no qa lane.</summary>
    public string? QaHold { get; init; }

    /// <summary>The shas of the qa lane's "qa passed sha" and "OK #pr at sha" lines that came after that hold; one naming the head lifts it.</summary>
    public IReadOnlyList<string> QaPassedShas { get; init; } = [];

    /// <summary>Whether the team's review.mode is "counts": no OK is needed, only a standing HOLD refuses.</summary>
    public bool CountsMode { get; init; }

    /// <summary>Whether the line after that OK says "qa not yet": a UI pull request qa hasn't passed.</summary>
    public bool QaNotYet { get; init; }

    /// <summary>The sha of a "qa passed sha" line right after that OK; null when there is none (no qa requirement).</summary>
    public string? QaSha { get; init; }

    /// <summary>In review.mode counts, the sender of the pull request's first ready, dismissed or not, that isn't marked not-owner (`inbox-dismiss --not-owner`): only its readies, by that name or from the socket of that first ready, (and readies with no sender name) count; null outside counts mode, with no ready, or when that ready had no sender name.</summary>
    public string? ReadyOwner { get; init; }

    /// <summary>The sender of the newest ready that did not count because <see cref="ReadyOwner"/> owns the readies; null when no such ready came after the one that counts.</summary>
    public string? IgnoredReadyFrom { get; init; }

    /// <summary>The sha on the first line of that ignored ready; null when there is none or it names no sha.</summary>
    public string? IgnoredReadySha { get; init; }

    /// <summary>The sha on the first line of the newest ready message for the pull request that counts (a ready marked not-owner never does); null when there is no such message.</summary>
    public string? ReadySha { get; init; }

    /// <summary>Whether that ready message has a line that is exactly "0 passed, 0 skipped, 0 failed (build only)" once trimmed, in any case: the lane built and ran no test. In review.mode counts it stands in for a count line that passed tests.</summary>
    public bool BuildOnly { get; init; }

    /// <summary>The count lines of that ready message.</summary>
    public IReadOnlyList<CountLine> Counts { get; init; } = [];
}
