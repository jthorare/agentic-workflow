using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>One run on a workflow's runs list: status as a glyph and a word, trigger, revision, when, and why it failed.</summary>
internal sealed class RunRowViewModel : ObservableObject
{
    private readonly WorkflowRunRowView _row;
    private readonly TimeProvider _clock;
    private readonly string _workflowName;

    internal RunRowViewModel(WorkflowRunRowView row, TimeProvider clock, string workflowName = "")
    {
        (_row, _clock, _workflowName) = (row, clock, workflowName);
        (Id, Status) = (row.Id, row.Status);
        (Tone, ChipWord, ChipGlyph, ChipToneWord, var undone) = RunStatus.Chip(row.Status, row.Outcome);
        TriggerText = Labels.WfTriggerWord(row.Trigger);
        RevisionText = Labels.WfRunRevision(row.Revision);
        var live = RunStatus.IsLive(row.Status);
        ErrorText = row.FailureSentence ?? row.Error ?? string.Empty;   // why: Sindri's sentence when it has one, never "node 'check' failed: SND-..." (#3304)
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        StartedAt = row.StartedAt;
        TriggerWords = Labels.WfRunTriggerWords(row.Trigger);
        RevisionShort = string.Create(culture, $"r{row.Revision}");
        var seconds = row.Seconds ?? (row.EndedAt is { } ended && !live ? (ended - row.StartedAt).TotalSeconds : (double?)null);
        DurationText = seconds is { } s and >= 0 ? Labels.WfDuration(s) : string.Empty;
        ResultText = undone ? Labels.WfRunEndedResult(ChipWord, row.Result) : ResultOf(row, ChipWord);
        SubjectText = row.Subject ?? string.Empty;
        Age();
    }

    /// <summary>Words the row's times again from the clock now (the shell's one-second beat calls it).</summary>
    internal void Age()
    {
        var live = RunStatus.IsLive(Status);
        var at = live ? _row.StartedAt : _row.EndedAt ?? _row.StartedAt;   // past a day the row names the day and time, not "1d ago" (#3305)
        WhenText = Labels.WfRunWhen(live, at, _clock);
        TimeText = Labels.WfRunTime(_row.StartedAt, _clock);   // under a day the age, past it the day and time like WhenText (#3305)
        var local = TimeZoneInfo.ConvertTime(_row.StartedAt, _clock.LocalTimeZone);
        TimeTip = Labels.WfDayTime(local, seconds: true) + "\n" + Labels.WfExactAge(_clock.GetUtcNow() - _row.StartedAt) + "\n" + Id;   // the id stays reachable here: the row's name no longer says it (#3360)
        if (!DidNotStart)
        {
            var name = Labels.WfRunRowName(_workflowName, WhenText, ChipWord.ToLowerInvariant(), TriggerText.ToLowerInvariant(), ErrorText);
            Name = HasSubject ? SubjectText + ", " + name : name;
        }
    }

    // A failed row with Sindri's sentence reads it in the Result cell, never "node 'check' failed: SND-..." (#3304); a Starting placeholder has no result yet: the column says what it is.
    private static string ResultOf(WorkflowRunRowView row, string word) =>
        string.Equals(row.Status, "failed", StringComparison.Ordinal) && row.FailureSentence is { Length: > 0 } sentence
            ? sentence
            : row.Result is { } result ? RunResult.ListResult(result) : row.Error ?? (string.Equals(row.Status, "starting", StringComparison.Ordinal) ? word : string.Empty);

    /// <summary>True when this Starting placeholder waited 10 s and no run row came: it says the run did not start and offers Retry.</summary>
    public bool DidNotStart { get; private set { Set(ref field, value); OnChanged(nameof(IsShownStatus)); } }

    /// <summary>True when the status chip and the age show: everything but a placeholder that did not start.</summary>
    public bool IsShownStatus => !DidNotStart;

    /// <summary>"The run didn't start."</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string DidNotStartText => Labels.WfRunDidNotStart;

    /// <summary>The Retry button's words.</summary>
    public string RetryText => Labels.WfRunStartRetry;

    /// <summary>What to do about a run that did not start.</summary>
    public string DidNotStartHint => Labels.WfRunDidNotStartHint;
#pragma warning restore CA1822, MA0041

    /// <summary>Turns a Starting placeholder into the "didn't start" row.</summary>
    internal void MarkDidNotStart()
    {
        DidNotStart = true;
        Name = Labels.WfRunRowName(_workflowName, WhenText, Labels.WfRunDidNotStart.TrimEnd('.').ToLowerInvariant(), string.Empty, string.Empty);
    }

    /// <summary>The run's id.</summary>
    public string Id { get; }

    /// <summary>The served status: starting (a Run now placeholder), running, waiting, queued, succeeded, failed, skipped or cancelled.</summary>
    public string Status { get; }

    /// <summary>The chip's tone; the glyph and word carry the status too.</summary>
    public ChipTone Tone { get; }

    /// <summary>True for a failed run (the error colour).</summary>
    public bool IsError => Tone == ChipTone.Fail;

    /// <summary>The chip's word without its glyph.</summary>
    public string ChipWord { get; }

    /// <summary>The chip's glyph.</summary>
    public string ChipGlyph { get; }

    /// <summary>The chip's StateChipView tone: ok, running, waiting, error or neutral.</summary>
    public string ChipToneWord { get; }

    /// <summary>The time cell: "22m ago".</summary>
    public string TimeText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The time cell's tip, two lines: the date and time, then "7h 42m ago".</summary>
    public string TimeTip { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The trigger in words: "By hand", "On schedule", "From the CLI", "By an agent".</summary>
    public string TriggerWords { get; }

    /// <summary>"r2".</summary>
    public string RevisionShort { get; }

    /// <summary>"10 s", or empty while it runs.</summary>
    public string DurationText { get; }

    /// <summary>The one-line result.</summary>
    public string ResultText { get; }

    public string SubjectText { get; }

    public bool HasSubject => SubjectText.Length > 0;

    /// <summary>When it started; the date filter reads it.</summary>
    internal DateTimeOffset StartedAt { get; }

    /// <summary>True when the run's tick box is on (Compare takes two).</summary>
    public bool IsSelected { get; set => Set(ref field, value); }

    /// <summary>"Manual", "Schedule".</summary>
    public string TriggerText { get; }

    /// <summary>"Revision 1".</summary>
    public string RevisionText { get; }

    /// <summary>"Started 2m ago" while it is live, "Ended 5m ago" after; past a day "Ended yesterday 07:00" or "Ended Mar 1 07:00".</summary>
    public string WhenText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Why it failed: Sindri's sentence, else the error as served; empty otherwise.</summary>
    public string ErrorText { get; }

    /// <summary>True when the run has an error.</summary>
    public bool HasError => ErrorText.Length > 0;

    /// <summary>The row's accessible name.</summary>
    public string Name { get; private set => Set(ref field, value); } = string.Empty;
}
