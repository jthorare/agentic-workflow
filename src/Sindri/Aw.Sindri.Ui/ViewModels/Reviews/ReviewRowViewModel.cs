using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One PR on the Reviews list (review page spec §6.1, mockup list-main): title, ref, author, age, CI, required checks and the doc column. A refresh updates the row in place, so focus stays on it.</summary>
internal sealed class ReviewRowViewModel : ObservableObject
{
    internal ReviewRowViewModel(ReviewRowView row, string? login, DateTimeOffset now)
    {
        Ref = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{row.Repo}#{row.Number}");
        (Repo, Number, Href) = (row.Repo, row.Number, row.Href);
        Update(row, login, now);
    }

    /// <summary>The PR's title.</summary>
    public string Title { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"acme/api#2071"; a row's identity across refreshes.</summary>
    public string Ref { get; }

    /// <summary>The author, or "you" for review.login.</summary>
    public string Author { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The author's login as served: a search matches it, also on the viewer's own rows.</summary>
    internal string Login { get; private set; } = string.Empty;

    /// <summary>Since it opened: "5 h", "2 d".</summary>
    public string Age { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"passing", "failing", "running" or "no CI".</summary>
    public string Ci { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The CI state's glyph, never color alone (§6.4).</summary>
    public StateGlyph CiGlyph
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasCiGlyph));
        }
    }

    /// <summary>True when the CI state has a glyph to draw; with no CI the icon's slot is hidden.</summary>
    public bool HasCiGlyph => CiGlyph != StateGlyph.None;

    /// <summary>"2 open", "none open"; empty when the project decides none.</summary>
    public string Required { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"claims a doc" or "no doc named".</summary>
    public string Doc { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The PR's label names, in the order GitHub lists them; empty when it has none.</summary>
    public IReadOnlyList<string> LabelNames { get; private set; } = [];

    /// <summary>True when the PR has labels to draw.</summary>
    public bool HasLabels => LabelNames.Count > 0;

    /// <summary>"approved" or "changes requested"; empty when no reviewer gave a verdict.</summary>
    public string DecisionText { get; private set; } = string.Empty;

    /// <summary>True when the reviewers' verdicts add up to an approval.</summary>
    public bool IsApproved { get; private set; }

    /// <summary>True when a reviewer asks for changes.</summary>
    public bool IsChangesRequested { get; private set; }

    /// <summary>True when there is a decision chip to draw.</summary>
    public bool HasDecision => DecisionText.Length > 0;

    /// <summary>The comment count ("3"); empty when it is not known or zero.</summary>
    public string Comments { get; private set; } = string.Empty;

    /// <summary>True when the PR has comments to count.</summary>
    public bool HasComments => Comments.Length > 0;

    /// <summary>What the row's tooltip adds: the required checks and the design doc, which the row has no column for.</summary>
    public string DetailTip { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>"review requested", "reviewed, 2 new commits"; null in Yours.</summary>
    public string? WaitingChip
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasWaitingChip));
        }
    }

    /// <summary>True for a draft PR (the "draft" chip).</summary>
    public bool IsDraft { get; private set => Set(ref field, value); }

#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    /// <summary>The draft chip's word.</summary>
    public string DraftText => Labels.ReviewsDraft;
#pragma warning restore CA1822, MA0041

    /// <summary>True when there is a waiting chip to draw.</summary>
    public bool HasWaitingChip => WaitingChip is not null;

    /// <summary>The row's screen-reader name: title, ref, waiting, author, age, CI, required and doc in one line.</summary>
    public string AutomationName { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The PR's head commit as last served; null when the record has none.</summary>
    internal string? HeadSha { get; private set; }

    /// <summary>True when the viewer opened this PR before and its head has moved since: the row is bold with a dot (#5525 R2).</summary>
    public bool IsUpdated { get; private set; }

    /// <summary>The dot's tooltip and screen-reader words.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string UpdatedName => Labels.ReviewsUpdatedName;
#pragma warning restore CA1822, MA0041

    /// <summary>Shows or clears the updated flag.</summary>
    /// <param name="updated">True when the head moved since the viewer opened the PR.</param>
    internal void ShowUpdated(bool updated)
    {
        if (IsUpdated == updated)
        {
            return;
        }

        IsUpdated = updated;
        OnChanged(nameof(IsUpdated));
        var suffix = ", " + Labels.ReviewsUpdatedName;
        AutomationName = updated ? AutomationName + suffix : AutomationName.Replace(suffix, string.Empty, StringComparison.Ordinal);
    }

    /// <summary>The page model's path ("/reviews/acme/api/2071").</summary>
    internal string Href { get; }

    /// <summary>owner/name.</summary>
    internal string Repo { get; }

    /// <summary>The PR number.</summary>
    internal int Number { get; }

    /// <summary>Shows the PR as last served.</summary>
    /// <param name="row">The served row.</param>
    /// <param name="login">review.login.</param>
    /// <param name="now">The clock.</param>
    internal void Update(ReviewRowView row, string? login, DateTimeOffset now)
    {
        Title = row.Title;
        HeadSha = row.HeadSha;
        Login = row.Author;
        Author = login is not null && string.Equals(row.Author, login, StringComparison.Ordinal) ? Labels.ReviewsYou : row.Author;
        Age = Labels.ReviewsAge(now - row.OpenedAt);
        (Ci, CiGlyph) = CiOf(row.Ci);
        Required = row.RequiredText ?? (string.Equals(row.RequiredState, "noneNamed", StringComparison.Ordinal) ? Labels.ReviewsRequiredNone : Labels.ReviewsRequiredUnread);
        Doc = row.ClaimsDoc ? Labels.ReviewsClaimsDoc : Labels.ReviewsNoDoc;
        WaitingChip = row.WaitingText;
        IsDraft = row.Draft;
        ShowReview(row);
        ShowWords(row);
    }

    // The tip and the spoken name, from the parts set before.
    private void ShowWords(ReviewRowView row)
    {
        var notRun = NotRunOf(row);
        DetailTip = string.Join(" · ", new[] { notRun, Labels.ReviewsDetailTip(Required, Doc) }.Where(static p => p is not null));
        AutomationName = string.Join(
            ", ",
            new[] { Title, Ref, WaitingChip, LabelsName(), $"by {Author}", Age, notRun ?? $"CI {Ci}", HasDecision ? DecisionText : null, HasComments ? Labels.ReviewsCommentsName(row.CommentCount ?? 0) : null, $"required checks {Required}", Doc, IsUpdated ? Labels.ReviewsUpdatedName : null }.Where(p => p is not null));
    }

    private static (string Word, StateGlyph Glyph) CiOf(string ci) => ci switch
    {
        "pass" => (Labels.ReviewsCiPassing, StateGlyph.Ok),
        "fail" => (Labels.ReviewsCiFailing, StateGlyph.Down),
        "running" => (Labels.ReviewsCiRunning, StateGlyph.Stale),
        "cancelled" => (Labels.ReviewsCiNotRun, StateGlyph.Warning),
        "notRead" => (Labels.ReviewsCiUnread, StateGlyph.None),
        _ => (Labels.ReviewsCiNone, StateGlyph.None),
    };

    // "Bash tests didn't run": the column has room for the last two words only, so the tip and the spoken name say which check.
    private static string? NotRunOf(ReviewRowView row) => string.Equals(row.Ci, "cancelled", StringComparison.Ordinal) ? Labels.CheckNotRun(row.NotRun) : null;

    private string? LabelsName() => HasLabels ? Labels.ReviewsLabelsName(LabelNames) : null;

    // The labels, the decision and the comment count of the served row.
    private void ShowReview(ReviewRowView row)
    {
        LabelNames = row.Labels ?? [];
        (DecisionText, IsApproved, IsChangesRequested) = row.Decision switch
        {
            "approved" => (Labels.ReviewsDecisionApproved, true, false),
            "changes" => (Labels.ReviewsDecisionChanges, false, true),
            _ => (string.Empty, false, false),
        };
        Comments = row.CommentCount is > 0 and var count ? count.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        foreach (var name in new[] { nameof(LabelNames), nameof(HasLabels), nameof(DecisionText), nameof(IsApproved), nameof(IsChangesRequested), nameof(HasDecision), nameof(Comments), nameof(HasComments) })
        {
            OnChanged(name);
        }
    }
}
