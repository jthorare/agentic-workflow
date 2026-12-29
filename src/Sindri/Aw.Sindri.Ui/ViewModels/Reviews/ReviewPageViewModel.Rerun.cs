using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Run the failed checks again (<see cref="ReviewPageViewModel"/>, continued; issue 2980): only a press sends it.</summary>
internal sealed partial class ReviewPageViewModel
{
    // why: GitHub shows a new run after some seconds; a few reads and then the person's Reload, as each read costs requests
    private static readonly int[] _rerunLooks = [3, 10, 30, 60];

    private string _rerunHead = string.Empty;   // repo#number@sha the row is about
    private int _failed;
    private int _failedAtPress;
    private bool _sending;
    private bool _waiting;
    private string _refused = string.Empty;   // the checks GitHub left out, said until the head changes or the next press
    private CancellationTokenSource? _rerunWait;

    /// <summary>True when the head on screen has a failed check, or a press still has something to say.</summary>
    public bool ShowsRerun => _failed > 0 || RerunNote.Length > 0;

    /// <summary>"2 checks failed"; empty once none failed.</summary>
    public string RerunSummary => _failed > 0 ? Labels.ReviewRerunFailed(_failed) : string.Empty;

    /// <summary>True when the button shows: something failed.</summary>
    public bool ShowsRerunButton => _failed > 0;

    /// <summary>False while a press is on its way or its new run is awaited, and on an old page.</summary>
    public bool CanRerun => _failed > 0 && !_sending && !_waiting && !_behind;

    /// <summary>What the last press led to; empty before a press.</summary>
    public string RerunNote { get; private set; } = string.Empty;

    /// <summary>Asks GitHub to run the failed checks of the head on screen again, then looks for the new run.</summary>
    /// <param name="cancellationToken">Cancels the press.</param>
    /// <returns>When the new run shows, or the page gave up looking.</returns>
    internal async Task RerunFailedChecks(CancellationToken cancellationToken)
    {
        if (!CanRerun || _url is not { } url)
        {
            return;
        }

        var head = _rerunHead;
        (_sending, _failedAtPress, _refused) = (true, _failed, string.Empty);
        SayRerun(string.Empty);
        var sent = await _api.RerunReviewChecks(url, _repo, _number, new ReviewRerunSend(head[(head.IndexOf('@', StringComparison.Ordinal) + 1)..]), cancellationToken).ConfigureAwait(true);
        if (!string.Equals(head, _rerunHead, StringComparison.Ordinal))
        {
            return;   // another pull request or a newer head is on screen: it says nothing about this press
        }

        _sending = false;
        _waiting = sent is { IsSuccess: true, Value.Rerun: > 0 };
        _refused = sent is { IsSuccess: true, Value.Refused: { Count: > 0 } left } ? Labels.ReviewRerunRefused(left) : string.Empty;
        SayRerun(sent.IsError ? sent.Error.Message
            : sent.Value.Unsure ? Labels.ReviewRerunUnsure
            : sent.Value.Rerun == 0 ? Labels.ReviewRerunNone
            : Joined(Labels.ReviewRerunWaiting(sent.Value.Rerun)));
        if (_waiting)
        {
            await LookForNewRun(head, cancellationToken).ConfigureAwait(true);
        }
    }

    private async Task LookForNewRun(string head, CancellationToken cancellationToken)
    {
        StopRerunWait();
        var wait = _rerunWait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = wait.Token;
        try
        {
            foreach (var seconds in _rerunLooks)
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), Clock, token).ConfigureAwait(true);
                await Read(cached: false, token).ConfigureAwait(true);
                if (!_waiting || !string.Equals(head, _rerunHead, StringComparison.Ordinal))
                {
                    return;
                }
            }

            _waiting = false;
            SayRerun(Joined(Labels.ReviewRerunNotSeen));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // the page was left or shows another pull request
        }
    }

    // The new run shows when a check of the head runs again, or fewer have failed than at the press.
    private void ShowRerun(ReviewPage page)
    {
        var head = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{page.Pr.Repo}#{page.Pr.Number}@{page.Pr.Head.Sha}");
        if (!string.Equals(head, _rerunHead, StringComparison.Ordinal))
        {
            ClearRerun();
            _rerunHead = head;
        }

        var ci = page.Panels.FirstOrDefault(p => string.Equals(p.Id, "ci", StringComparison.Ordinal));
        if (ci is not null && string.Equals(ci.State, "error", StringComparison.Ordinal))
        {
            RerunChanged();   // CI couldn't be read, so what it said before stands
            return;
        }

        var runs = ci?.Data.Runs ?? [];
        _failed = runs.Count(r => RunGlyph(r) == StateGlyph.Down);
        if (_waiting && (_failed < _failedAtPress || runs.Any(r => RunGlyph(r) == StateGlyph.Stale)))
        {
            _waiting = false;
            RerunNote = _refused;
        }

        RerunChanged();
    }

    private void ClearRerun()
    {
        StopRerunWait();
        (_rerunHead, _failed, _sending, _waiting, _refused) = (string.Empty, 0, false, false, string.Empty);
        SayRerun(string.Empty);
    }

    private void StopRerunWait()
    {
        _rerunWait?.Cancel();
        _rerunWait?.Dispose();
        _rerunWait = null;
    }

    private string Joined(string note) => _refused.Length == 0 ? note : note + " " + _refused;

    private void SayRerun(string note)
    {
        RerunNote = note;
        RerunChanged();
    }

    private void RerunChanged()
    {
        OnChanged(nameof(ShowsRerun));
        OnChanged(nameof(RerunSummary));
        OnChanged(nameof(ShowsRerunButton));
        OnChanged(nameof(CanRerun));
        OnChanged(nameof(RerunNote));
    }
}
