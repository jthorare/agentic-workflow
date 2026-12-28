using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A person's presses on a finding (<see cref="ReviewFindingsViewModel"/>, continued). Only <see cref="Post"/> sends anything.</summary>
internal sealed partial class ReviewFindingsViewModel
{
    private const string Dismissed = "dismissed";
    private const string Posted = "posted";

    private static readonly HashSet<string> _noAnswer = new(StringComparer.Ordinal) { SindriUiErrors.Unreachable.Code, SindriUiErrors.BadAnswer.Code, "SND-API-002", "SND-API-005" };

    private readonly Dictionary<string, string> _marks = new(StringComparer.Ordinal);

    /// <summary>Posts the finding as a comment on its line. A press while one posts does nothing.</summary>
    internal async Task Post(ReviewFindingViewModel finding, CancellationToken cancellationToken)
    {
        if (!finding.CanPost || string.IsNullOrWhiteSpace(finding.Draft) || _url is not { } url || _result is not { } result || finding is not { Path: { } path, Line: { } line })
        {
            return;
        }

        var pull = _pull;   // why: the page may show another pull request by the time the answer is in
        finding.Posting();
        var send = new ReviewFindingSend(result.Head, path, line, finding.Draft, finding.Words);
        var told = await api.PostReviewFinding(url, _repo, _number, send, cancellationToken).ConfigureAwait(true);
        await Answered(pull, finding, send.Text, told).ConfigureAwait(true);
    }

    // What the answer to a post says about the finding; a finding on the pull request is remembered with the words that went out.
    private async Task Answered(string pull, ReviewFindingViewModel finding, string sent, Result<ReviewFindingPosted> told)
    {
        if (told.IsError ? NoAnswer(told.Error) : told.Value.Unsure)
        {
            finding.Told(posted: false, Labels.ReviewUnsure);
            return;
        }

        if (told.IsError)
        {
            finding.Told(posted: false, Labels.ReviewNotPosted(told.Error.Message));
            return;
        }

        var already = told.Value.Already;
        finding.Told(posted: true, already ? Labels.ReviewAlreadyPosted : Labels.ReviewPosted, already);
        await Keep(pull, finding, already ? Posted : $"{Posted}\n{sent.Trim()}").ConfigureAwait(true);
    }

    /// <summary>Folds the finding away.</summary>
    internal Task Dismiss(ReviewFindingViewModel finding)
    {
        if (!finding.CanDismiss)
        {
            return Task.CompletedTask;
        }

        finding.Marked(dismissed: true, posted: false);
        return Keep(_pull, finding, Dismissed);
    }

    /// <summary>Brings a dismissed finding back.</summary>
    internal Task Undo(ReviewFindingViewModel finding)
    {
        finding.Marked(dismissed: false, posted: false);
        return Keep(_pull, finding, state: null);
    }

    // why: a request that got no readable answer may still have posted, so the app never calls it "not posted"
    // (SND-API-002 and -005: Sindri gave up or broke part way, maybe after GitHub took it)
    private static bool NoAnswer(Error error) => _noAnswer.Contains(error.Code);

    // why: the finding's words can be long, and the preferences keep one entry per finding
    private static string Stamp(ReviewFindingViewModel finding) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(finding.Key)))[..32];

    private async Task Keep(string pull, ReviewFindingViewModel finding, string? state)
    {
        var stamp = Stamp(finding);
        if (string.Equals(pull, _pull, StringComparison.Ordinal))
        {
            Mark(stamp, state);
        }

        if (preferences is not null)
        {
            await preferences.Update(p => p with { ReviewsFindings = p.WithFindingMark(pull, stamp, state) }).ConfigureAwait(true);
        }
    }

    private void Mark(string stamp, string? state)
    {
        if (state is null)
        {
            _ = _marks.Remove(stamp);
        }
        else
        {
            _marks[stamp] = state;
        }
    }

    private async Task ReadMarks(CancellationToken cancellationToken)
    {
        _marks.Clear();
        if (preferences is null)
        {
            return;
        }

        try
        {
            // why: a press a moment ago may still wait in the write queue
            await preferences.Flush().ConfigureAwait(true);
            var stored = await preferences.Load(cancellationToken).ConfigureAwait(true);
            foreach (var (stamp, state) in stored.ReviewsFindings?.GetValueOrDefault(_pull) ?? new Dictionary<string, string>(StringComparer.Ordinal))
            {
                _marks[stamp] = state;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the marks are a convenience: GitHub's own marker stops a second post
        }
    }

    // why: a finding that isn't on a line of this head says why, and what the viewer did before comes back with it
    private void Place(ReviewRunResult result, bool current, IReadOnlyList<ReviewFindingViewModel> unplaced)
    {
        foreach (var finding in result.Findings)
        {
            var why = !current ? Labels.ReviewNoPostOlder : unplaced.Contains(finding) ? Labels.ReviewNoPostLine : string.Empty;
            finding.Stands(why);
            var mark = _marks.GetValueOrDefault(Stamp(finding));
            // a posted mark is "posted", then a line break and the words that went out when they are known
            var words = mark?.Split('\n', 2);
            var posted = string.Equals(words?[0], Posted, StringComparison.Ordinal);
            finding.Marked(dismissed: string.Equals(mark, Dismissed, StringComparison.Ordinal), posted, posted && words is [_, var sent] ? sent : null);
        }
    }
}
