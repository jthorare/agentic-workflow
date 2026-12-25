using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>"Run failed checks again" (<see cref="ReviewPageViewModel"/>, continued; issue 3099).</summary>
internal sealed partial class ReviewPageViewModel
{
    // the answers after which the checks on the screen are old
    private static readonly string[] _rereads = ["rerun", "partial", "partial-running", "moved"];

    /// <summary>True when a GitHub Actions run of the head failed.</summary>
    public bool CanRerun { get; private set => Set(ref field, value); }

    /// <summary>How the last press ended; empty before one.</summary>
    public string RerunText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Runs the failed checks of the head on the screen again. A press while one is on its way does nothing.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>When the answer is shown.</returns>
    internal async Task RerunChecks(CancellationToken cancellationToken)
    {
        if (_url is not { } url || State != ReviewPageState.Ready || !CanRerun || !Draft.IsRerunIdle)
        {
            return;
        }

        var (repo, number, draft) = (_repo, _number, Draft);
        (draft.IsRerunIdle, RerunText) = (false, Labels.ReviewRerunAsking);
        try
        {
            var answer = await _api.RerunReviewChecks(url, repo, number, new ReviewRerunSend(_head), cancellationToken).ConfigureAwait(true);
            if (!ReferenceEquals(draft, Draft))
            {
                return;   // another PR is shown now
            }

            RerunText = answer.IsError ? Labels.InstanceRefused(answer.Error) : Labels.ReviewRerun(answer.Value);
            if (answer.IsSuccess && _rereads.Contains(answer.Value.Outcome, StringComparer.Ordinal))
            {
                await Read(cancellationToken).ConfigureAwait(true);
            }
        }
        finally
        {
            draft.IsRerunIdle = true;
        }
    }

    private void ShowRerun(ReviewPage page) =>
        CanRerun = page.Panels.SelectMany(static p => p.Data.Runs ?? []).Any(static r => string.Equals(r.App, "github-actions", StringComparison.Ordinal) && RunGlyph(r) == StateGlyph.Down);
}
