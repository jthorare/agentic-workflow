namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The Reviews sidebar's two entries: the PRs that ask for the owner's review, and the owner's own open PRs.</summary>
internal enum ReviewBoard
{
    /// <summary>Needs My Review.</summary>
    NeedsMyReview,

    /// <summary>My PRs.</summary>
    MyPrs,
}
