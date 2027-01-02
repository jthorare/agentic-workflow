using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The chat pane and the custom buttons of the page (<see cref="ReviewPageViewModel"/>, continued; #5525 R3): both follow the PR the page shows.</summary>
internal sealed partial class ReviewPageViewModel
{
    /// <summary>The review's findings on the diff (issue 6742).</summary>
    public ReviewFindingsViewModel Findings { get; }

    /// <summary>The page is on screen again: a page read that leaving cut short runs again, else the review is asked for.</summary>
    internal void Return()
    {
        if (State == ReviewPageState.Loading)
        {
            _ = Read(cached: true, CancellationToken.None);
        }
        else
        {
            Findings.Resume();
        }
    }

    private void BindSide(ReviewPrView pr)
    {
        if (_url is not { } api)
        {
            return;
        }

        Chat.Bind(api, pr.Repo, pr.Number, pr.Url, pr.Title);
        Findings.Bind(api, new ReviewFindingsTarget(pr.Repo, pr.Number, pr.Url, pr.Head.Sha));
        Actions.Bind(new ReviewActionTarget(api, pr.Repo, pr.Number, pr.Url, pr.Head.Branch, pr.Base));
        _ = Chat.LoadWidth(CancellationToken.None);
        _ = Actions.Load(CancellationToken.None);
    }

    /// <summary>Cmd+click (Ctrl+click off macOS) on the PR's title: a citation of the PR goes to the chat input.</summary>
    internal void CitePull() => Chat.Cite(ReviewCitations.Pull(_repo, _number, Title));
}
