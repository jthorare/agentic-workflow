namespace Aw.Judge.Tests.Replay;

/// <summary>The confusion matrix of one gate's replay: per-class precision and recall, the false-interrupt rate, the pre-rule share and its p95 time.</summary>
/// <param name="rows">The replayed cases.</param>
/// <param name="isInterrupt">Whether a decision stops or wakes someone (wake-gate send, ask-check ask, a brief that is not ready, a reported trait).</param>
internal sealed class ReplayMatrix(IReadOnlyList<ReplayRow> rows, Func<string, bool> isInterrupt)
{
    private IReadOnlyList<ReplayRow> Rows { get; } = rows;

    private Func<string, bool> IsInterrupt { get; } = isInterrupt;

    /// <summary>Correct decisions over all cases.</summary>
    public double Accuracy => Rows.Count == 0 ? 0 : (double)Rows.Count(static r => r.Expected == r.Actual) / Rows.Count;

    /// <summary>Of the cases the gate interrupted on, the share that should not have been (over the cases that should not).</summary>
    public double FalseInterruptRate => Rate(
        Rows.Count(r => !IsInterrupt(r.Expected) && IsInterrupt(r.Actual)),
        Rows.Count(r => !IsInterrupt(r.Expected)));

    /// <summary>The share of cases that should interrupt and did.</summary>
    public double InterruptRecall => Rate(
        Rows.Count(r => IsInterrupt(r.Expected) && IsInterrupt(r.Actual)),
        Rows.Count(r => IsInterrupt(r.Expected)));

    /// <summary>The share of all cases the gate interrupted on (the wake rate, the interrupt rate).</summary>
    public double InterruptRate => Rate(Rows.Count(r => IsInterrupt(r.Actual)), Rows.Count);

    /// <summary>The share of cases a pre-rule settled without a model.</summary>
    public double PreRuleRate => Rate(Rows.Count(static r => r.ByPreRule), Rows.Count);

    /// <summary>The 95th percentile of the pre-rule's run time in milliseconds; 0 when none was timed.</summary>
    public double P95PreRuleMs
    {
        get
        {
            var times = Rows.Where(static r => r.PreRuleMs is not null).Select(static r => r.PreRuleMs!.Value).Order().ToArray();
            return times.Length == 0 ? 0 : times[(int)Math.Ceiling(times.Length * 0.95) - 1];
        }
    }

    /// <summary>Of the cases the gate gave this decision, the share that should have.</summary>
    /// <param name="decision">The decision.</param>
    /// <returns>The precision; 1 when the gate never gave it.</returns>
    public double Precision(string decision)
    {
        var given = Rows.Count(r => r.Actual == decision);
        return given == 0 ? 1 : (double)Rows.Count(r => r.Actual == decision && r.Expected == decision) / given;
    }

    /// <summary>Of the cases that should get this decision, the share that did.</summary>
    /// <param name="decision">The decision.</param>
    /// <returns>The recall; 1 when none should.</returns>
    public double Recall(string decision)
    {
        var wanted = Rows.Count(r => r.Expected == decision);
        return wanted == 0 ? 1 : (double)Rows.Count(r => r.Actual == decision && r.Expected == decision) / wanted;
    }

    /// <summary>The cases the gate got wrong, for a failure message.</summary>
    /// <returns>One 'id: expected X, got Y' per miss.</returns>
    public IReadOnlyList<string> Misses() =>
        [.. Rows.Where(static r => r.Expected != r.Actual).Select(static r => $"{r.Id}: expected {r.Expected}, got {r.Actual}")];

    private static double Rate(int part, int whole) => whole == 0 ? 0 : (double)part / whole;
}
