namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>What a person does with a finding: post it as a comment, change its words first, or dismiss it (<see cref="ReviewFindingViewModel"/>, continued).</summary>
internal sealed partial class ReviewFindingViewModel : ObservableObject
{
    private static readonly string[] _state = [nameof(CanPost), nameof(CanEdit), nameof(CanDismiss), nameof(IsPosting), nameof(Draft), nameof(ShowsDraft), nameof(CommentLabel), nameof(WhyNoPost), nameof(HasWhyNoPost), nameof(IsDismissed), nameof(IsOpen), nameof(IsPosted), nameof(IsEditing), nameof(PostNote), nameof(HasPostNote)];

    /// <summary>Tells this finding from the others of its pull request, also after a reopen.</summary>
    public string Key => string.Join('\n', Place, Reason);

    /// <summary>The comment as the person has it: the reviewer's own, else what goes wrong.</summary>
    public string Draft
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsDraft));
        }
    } = ReviewMentions.Quoted(string.IsNullOrWhiteSpace(comment) ? reason : comment);

    /// <summary>Whether the comment is drawn apart: it says something else than the finding, and no box shows it.</summary>
    public bool ShowsDraft => !IsEditing && !(IsPosted && WordsUnknown) && !string.Equals(Draft, Reason, StringComparison.Ordinal);

    /// <summary>What the words drawn apart are: the comment to post, or the one posted.</summary>
    public string CommentLabel => IsPosted ? Labels.ReviewCommentPosted : Labels.ReviewCommentName;

    /// <summary>Whether a post is under way: the words can't change then.</summary>
    public bool IsPosting { get; private set; }

    // why: only a finding on a line of the head on screen can be posted
    private bool OnLine { get; set; }

    // why: a post that was there already may hold other words than the box does
    private bool WordsUnknown { get; set; }

    /// <summary>Whether it can be folded away: not one that is on the pull request, or on its way there.</summary>
    public bool CanDismiss => !IsPosted && !IsPosting;

    /// <summary>The reviewer's words the post is told apart by.</summary>
    public string Words { get; } = reason;

    /// <summary>Whether it can be posted on a line now.</summary>
    public bool CanPost => OnLine && !IsPosted && !IsDismissed && !IsPosting;

    /// <summary>Whether the text box can be opened: the same as posting.</summary>
    public bool CanEdit => CanPost && !IsEditing;

    /// <summary>Why it can't be posted, in words; empty when it can.</summary>
    public string WhyNoPost { get; private set; } = string.Empty;

    public bool HasWhyNoPost => WhyNoPost.Length > 0 && !IsDismissed && !IsPosted;

    /// <summary>Whether it is dismissed.</summary>
    public bool IsDismissed { get; private set; }

    public bool IsOpen => !IsDismissed;

    /// <summary>Whether it is on the pull request.</summary>
    public bool IsPosted { get; private set; }

    /// <summary>Whether its text box is open.</summary>
    public bool IsEditing { get; private set; }

    /// <summary>How the last post went; empty before one.</summary>
    public string PostNote { get; private set; } = string.Empty;

    public bool HasPostNote => PostNote.Length > 0 && !IsDismissed;

    public string FindingEditName => $"{Labels.ReviewCommentName}: {Place}";

    /// <summary>Opens the text box.</summary>
    internal void Edit() => Change(() => IsEditing = CanPost);

    /// <summary>Where the finding stands on the page shown now; <paramref name="why"/> is empty when it has a line.</summary>
    internal void Stands(string why) => Change(() => (OnLine, WhyNoPost) = (why.Length == 0, why));

    /// <summary>What the viewer did with it before; <paramref name="sent"/> is the words that went out, when they were kept.</summary>
    internal void Marked(bool dismissed, bool posted, string? sent = null) => Change(() =>
    {
        if (posted)
        {
            (WordsUnknown, Draft) = (sent is null, sent ?? Draft);
        }

        IsDismissed = dismissed;
        IsPosted = posted || IsPosted;
        PostNote = IsPosted && PostNote.Length == 0 ? Labels.ReviewPosted : PostNote;
    });

    /// <summary>A post is under way.</summary>
    internal void Posting() => Change(() => (IsPosting, PostNote) = (true, Labels.ReviewPosting));

    /// <summary>The post ended: <paramref name="posted"/> when the finding is on the pull request now; <paramref name="already"/> when other words may be there.</summary>
    internal void Told(bool posted, string note, bool already = false) => Change(() =>
    {
        WordsUnknown = already;
        (IsPosting, PostNote) = (false, note);
        (IsPosted, IsEditing) = (posted, IsEditing && !posted);
    });

    private void Change(Action change)
    {
        change();
        foreach (var name in _state)
        {
            OnChanged(name);
        }
    }
}
