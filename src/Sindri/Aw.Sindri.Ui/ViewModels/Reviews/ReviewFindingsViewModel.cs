using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// The review of the pull request on screen (issue 6742): "Review this change" runs the 'pr-review' workflow, which posts nothing; its findings are drawn
/// under their lines, and those the diff can't place are listed above it.
/// </summary>
internal sealed partial class ReviewFindingsViewModel(ISindriApi api, ReviewDiffViewModel diff, TimeProvider clock, Preferences? preferences) : ObservableObject, IDisposable
{
    private Uri? _url;
    private string _pull = string.Empty;
    private string _head = string.Empty;
    private CancellationTokenSource? _work;
    private ReviewRunResult? _result;
    private IReadOnlyList<ReviewFindingViewModel> _findings = [];   // of _result, made once: a redraw keeps the same ones, with a comment being edited or posted
    private string _resultRun = string.Empty;
    private string _repo = string.Empty;
    private int _number;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>"Review this change".</summary>
    public string ButtonText => Labels.ReviewThisChange;
#pragma warning restore CA1822, MA0041

    /// <summary>Running, failed with why, or the verdict; empty before any run.</summary>
    public string Status { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>What a press does beyond showing findings: its cost, and that it turns the workflow on when it does.</summary>
    public string Notice { get; private set => Set(ref field, value); } = Labels.ReviewCost;

    /// <summary>The findings the diff has no line for.</summary>
    public IReadOnlyList<ReviewFindingViewModel> Above { get; private set => Set(ref field, value); } = [];

    /// <summary>False while a review is read or runs.</summary>
    public bool CanReview { get; private set => Set(ref field, value); } = true;

    /// <summary>What is on screen is about to change: the view keeps the reader's place.</summary>
    internal event EventHandler? Drawing;

    /// <summary>The read or the run under way, or the last one.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The page shows this pull request at this head: its newest review is read and shown. A newer read of the same head draws what is known and asks
    /// again, as a review may run by now.
    /// </summary>
    internal void Bind(Uri url, ReviewFindingsTarget target)
    {
        var (pull, head) = (target.Pull, target.Head);
        (_repo, _number) = (target.Repo, target.Number);
        var same = string.Equals(pull, _pull, StringComparison.Ordinal) && string.Equals(head, _head, StringComparison.Ordinal);
        (_url, _pull, _head) = (url, pull, head);
        if (!same)
        {
            Forget();
        }
        else if (_result is not null)
        {
            Draw(_result);
        }

        if (same && !CanReview)
        {
            return;   // a read or a run is under way for this head: a newer page read must not end it
        }

        Work = Run(ReadNewest, CancellationToken.None);
    }

    /// <summary>The page is on screen again: the server says whether a review of this pull request runs, and that one is watched.</summary>
    internal void Resume()
    {
        if (CanReview)
        {
            Work = Run(ReadNewest, CancellationToken.None);
        }
    }

    /// <summary>"Review this change": one press starts one run, and a press while one runs does nothing.</summary>
    internal Task Review(CancellationToken cancellationToken) =>
        CanReview && _url is not null ? Work = Run(StartOne, cancellationToken) : Work;

    /// <inheritdoc />
    public void Dispose() => Stop();

    /// <summary>Leaves a run unwatched; it goes on in Sindri.</summary>
    internal void Stop()
    {
        _work?.Cancel();
        _work?.Dispose();
        _work = null;
        CanReview = true;
    }

    /// <summary>No pull request is on screen.</summary>
    internal void Clear()
    {
        Stop();
        (_url, _pull, _head, Notice) = (null, string.Empty, string.Empty, Labels.ReviewCost);
        Forget();
    }

    private void Forget() => (_result, Status, Above) = (null, string.Empty, []);

    // The findings on screen are of a review that isn't the newest any more.
    private void DropFindings()
    {
        Drawing?.Invoke(this, EventArgs.Empty);
        _ = diff.ShowFindings([]);
        (_result, Above) = (null, []);
    }

    private void Draw(ReviewRunResult result)
    {
        var current = !result.Moved && string.Equals(result.Head, _head, StringComparison.OrdinalIgnoreCase);
        Drawing?.Invoke(this, EventArgs.Empty);
        var unplaced = diff.ShowFindings(current ? _findings : []);
        Above = current ? unplaced : _findings;
        Place(current, Above);
        Status = Words(result, current);
    }

    private void Apply(WorkflowRunView run)
    {
        if (_result is not null && !string.Equals(run.Status, "succeeded", StringComparison.Ordinal))
        {
            DropFindings();
        }

        if (ReviewRunResult.IsGoing(run.Status))
        {
            Status = Labels.ReviewRunRunning;
            return;
        }

        if (string.Equals(run.Status, "succeeded", StringComparison.Ordinal) && ResultOf(run) is { } result)
        {
            Draw(result);
            return;
        }

        Status = Labels.ReviewRunEnded(run.Status, run.Error);
    }

    // why: an ended run doesn't change, so a second read of it keeps the findings, with a comment being edited or posted
    private ReviewRunResult? ResultOf(WorkflowRunView run)
    {
        if (_result is not null && string.Equals(run.Id, _resultRun, StringComparison.Ordinal))
        {
            return _result;
        }

        if (ReviewRunResult.Read(run) is not { } read)
        {
            return null;
        }

        (_result, _resultRun) = (read, run.Id);
        _findings = [.. read.Findings.Select(static f => new ReviewFindingViewModel(f.Path, f.Line, f.Severity, f.Reason, f.NamedPath, f.NamedLine, f.Comment))];
        return read;
    }

    // The verdict, the number of findings, and what was not read.
    private static string Words(ReviewRunResult result, bool current)
    {
        var parts = new List<string>
        {
            current ? Labels.ReviewVerdict(result.Verdict, result.Reason) : Labels.ReviewMadeFor(result.Head),
            Labels.ReviewCount(result.Findings.Count, partly: result.More > 0 || result.Unread.Count > 0),
        };
        if (result.More > 0)
        {
            parts.Add(Labels.ReviewMore(result.More));
        }

        if (result.Unread.Count > 0)
        {
            parts.Add(Labels.ReviewUnread(result.Unread));
        }

        return string.Join(' ', parts);
    }
}
