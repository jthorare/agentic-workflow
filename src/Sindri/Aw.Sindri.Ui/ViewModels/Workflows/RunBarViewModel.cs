namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One slot of a list row's strip of the last 10 runs: its outcome, its shape (a failed run is tall, a cancelled one hollow, one that did not do the work shorter, so colour is never the only cue) and the two tooltip lines.</summary>
internal sealed class RunBarViewModel : ObservableObject
{
    private readonly TimeProvider? _clock;
    private readonly string _prefix;
    private readonly DateTimeOffset _startedAt;

    private RunBarViewModel(string kind, string detailLine, TimeProvider? clock, string prefix, DateTimeOffset startedAt)
    {
        (Kind, DetailLine, _clock, _prefix, _startedAt) = (kind, detailLine, clock, prefix, startedAt);
        Age();
    }

    /// <summary>An empty slot: a short dash.</summary>
    internal static RunBarViewModel Empty { get; } = new("empty", string.Empty, clock: null, string.Empty, default);

    /// <summary>One run's bar.</summary>
    /// <param name="run">The served run.</param>
    /// <param name="clock">The clock the age and the date run on.</param>
    /// <returns>The bar.</returns>
    internal static RunBarViewModel Of(Api.Workflows.WorkflowRecentRunView run, TimeProvider clock)
    {
        var status = run.Status.ToLowerInvariant();
        var undone = Api.Workflows.RunOutcomeView.EndedWord(status, run.Outcome);
        var kind = string.Equals(status, "queued", StringComparison.Ordinal) || string.Equals(status, "waiting", StringComparison.Ordinal) ? "running" : undone is null ? status : "ended";
        var said = undone is null ? status : Labels.WfRunEnded(undone).Word.ToLowerInvariant();
        var number = run.Run[(run.Run.LastIndexOf(':') + 1)..];
        var local = TimeZoneInfo.ConvertTime(run.StartedAt, clock.LocalTimeZone);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var detail = Labels.WfDayTime(local, seconds: true);
        if (run.Seconds is { } seconds)
        {
            detail += string.Create(culture, $" \u00b7 {Math.Round(seconds, MidpointRounding.AwayFromZero)} s");
        }

        return new RunBarViewModel(kind, detail, clock, $"Run {number} \u00b7 {said} \u00b7 ", run.StartedAt);
    }

    /// <summary>Re-words the run's age in the tooltip from the clock now.</summary>
    internal void Age()
    {
        if (_clock is null)
        {
            return;
        }

        var line = _prefix + Labels.AgoWords(_clock.GetUtcNow() - _startedAt);
        if (!string.Equals(TitleLine, line, StringComparison.Ordinal))
        {
            TitleLine = line;
            OnChanged(nameof(TipText));
        }
    }

    /// <summary>The outcome: succeeded, ended (succeeded without doing the work), failed, cancelled, running or empty.</summary>
    public string Kind { get; }

    /// <summary>True for a failed run: a tall bar.</summary>
    public bool IsTall => string.Equals(Kind, "failed", StringComparison.Ordinal);

    /// <summary>True for a cancelled run: a hollow bar.</summary>
    public bool IsHollow => string.Equals(Kind, "cancelled", StringComparison.Ordinal);

    /// <summary>True for a run that succeeded without doing the work: a shorter bar than a succeeded one, in a quiet colour.</summary>
    public bool IsEnded => string.Equals(Kind, "ended", StringComparison.Ordinal);

    /// <summary>True for an empty slot.</summary>
    public bool IsEmpty => string.Equals(Kind, "empty", StringComparison.Ordinal);

    /// <summary>True for a bar drawn in the success colour (succeeded, or still running).</summary>
    public bool IsOk => string.Equals(Kind, "succeeded", StringComparison.Ordinal) || string.Equals(Kind, "running", StringComparison.Ordinal);

    /// <summary>The bar's height: tall for a failed run, a dash for an empty slot, lower for a run that did not do the work, short for the others.</summary>
    public double BarHeight => Kind switch
    {
        "failed" => 16,
        "empty" => 2,
        "ended" => 5,
        _ => 8,
    };

    /// <summary>The tooltip: the two lines joined, or null for an empty slot (no tooltip).</summary>
    public string? TipText => IsEmpty ? null : TitleLine + "\n" + DetailLine;

    /// <summary>"Run 499 \u00b7 failed \u00b7 22m ago"; empty for an empty slot.</summary>
    public string TitleLine { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"Sat 14 Nov 2026 \u00b7 10:20:18 \u00b7 10 s"; empty for an empty slot.</summary>
    public string DetailLine { get; }
}
