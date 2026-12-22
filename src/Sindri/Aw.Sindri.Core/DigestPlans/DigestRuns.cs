namespace Aw.Sindri.Core.DigestPlans;

/// <summary>
/// What failed and what recovered in a digest's window (issue 5255), folded one outcome at a time over what the last digest left behind. A success counts only after a failure, so a quiet day
/// of successes leaves nothing here.
/// </summary>
/// <param name="failing">What was failing when the window started.</param>
/// <param name="recovered">What had recovered before it.</param>
public sealed class DigestRuns(IReadOnlyList<string> failing, IReadOnlyList<string> recovered)
{
    private readonly SortedSet<string> _failing = new(failing, StringComparer.Ordinal);
    private readonly SortedSet<string> _recovered = new(recovered, StringComparer.Ordinal);
    private readonly SortedDictionary<string, DigestOutcome> _back = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _failures = new(StringComparer.Ordinal);

    /// <summary>What is failing now, in key order.</summary>
    public IReadOnlyList<string> Failing => [.. _failing];

    /// <summary>What failed at some time and works now, in key order.</summary>
    public IReadOnlyList<string> Recovered => [.. _recovered];

    /// <summary>The success that ended each failure inside this window, in key order; none for one that failed again after it.</summary>
    public IReadOnlyList<DigestOutcome> Back => [.. _back.Values];

    /// <summary>Adds the next outcome, in ledger order.</summary>
    /// <param name="outcome">The outcome.</param>
    public void Add(DigestOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (!outcome.Ok)
        {
            _failures[outcome.Key] = FailuresOf(outcome.Key) + 1;
            _ = _failing.Add(outcome.Key);
            _ = _recovered.Remove(outcome.Key);
            _ = _back.Remove(outcome.Key);
        }
        else if (_failing.Remove(outcome.Key))
        {
            _ = _recovered.Add(outcome.Key);
            _back[outcome.Key] = outcome;
        }
    }

    /// <summary>How many times <paramref name="key"/> failed in this window.</summary>
    /// <param name="key">What ran, or null.</param>
    /// <returns>The count; 0 for null.</returns>
    public int FailuresOf(string? key) => key is null ? 0 : _failures.GetValueOrDefault(key);
}
