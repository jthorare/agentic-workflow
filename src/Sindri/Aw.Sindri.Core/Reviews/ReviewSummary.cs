namespace Aw.Sindri.Core.Reviews;

/// <summary>What the Reviews list shows of a PR's CI and required checks, kept per head (PR review page spec §6.1, §6.2 "Cache").</summary>
/// <param name="Sha">The head commit it was decided on.</param>
/// <param name="Ci">The CI roll-up on that head.</param>
/// <param name="RequiredOpen">The open required checks; null when no check applies after the <c language="text">when</c> globs (a row then says noneNamed), or when the checks couldn't be decided and no count was stored (a row then says notRead, as does a row with no summary).</param>
/// <param name="At">When it was first decided; a later write for the same head and the same CI roll-up keeps it (#4333).</param>
/// <param name="FailedAt">When the oldest failing check on this head completed (#4506), for the Projects health "red for 3 d"; null when no failing run carried a time, which reads as <paramref name="At"/>.</param>
/// <param name="Known">What the writer knew about the required checks (#5067), so a null <paramref name="RequiredOpen"/> tells "names no checks" from "couldn't decide"; null on a summary stored before #5067, which reads as before (a null count is noneNamed).</param>
/// <param name="NotRun">The check that was cancelled ("Bash tests", "Bash tests and 1 more") when <paramref name="Ci"/> is <see cref="ReviewCi.Cancelled"/>; else null (#6883). Forge text.</param>
public sealed record ReviewSummary(string Sha, ReviewCi Ci, int? RequiredOpen, DateTimeOffset At, DateTimeOffset? FailedAt = null, RequiredChecksKnown? Known = null, string? NotRun = null)
{
    /// <summary>"none open", "2 open"; null when <see cref="RequiredOpen"/> is.</summary>
    public string? RequiredText => RequiredOpen is { } n ? (n == 0 ? "none open" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{n} open")) : null;

    /// <summary>The one rule every writer of a head's summary uses for <see cref="RequiredOpen"/> (#5066): null when no checks are named, the open count when decided, the kept value when the checks couldn't be decided.</summary>
    /// <param name="known">What the writer knows about the required checks.</param>
    /// <param name="open">The open count; read only when <paramref name="known"/> is <see cref="RequiredChecksKnown.Decided"/>.</param>
    /// <param name="kept">The head's stored <see cref="RequiredOpen"/>; null when nothing is stored.</param>
    /// <returns>The value to store.</returns>
    public static int? RequiredOpenFor(RequiredChecksKnown known, int open, int? kept) => known switch
    {
        RequiredChecksKnown.NoneNamed => null,
        RequiredChecksKnown.Decided => open,
        RequiredChecksKnown.Undecided => kept,
        _ => throw new ArgumentOutOfRangeException(nameof(known), known, message: null),
    };
}
