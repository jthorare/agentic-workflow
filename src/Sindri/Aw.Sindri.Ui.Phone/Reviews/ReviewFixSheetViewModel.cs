using System.Globalization;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>
/// Sends a finding to an agent as a fix task, or puts it on its line on GitHub. A line that a finger missed is corrected with Previous and Next, which also
/// take a person who hears the screen to any line.
/// </summary>
internal sealed class ReviewFixSheetViewModel : ReviewSheet
{
    private const int Limit = 2000;

    private readonly ReviewTarget _target;
    private readonly ReviewFixSource _source;
    private int _at;
    private string? _item;

    internal ReviewFixSheetViewModel(PhoneTabContext context, ReviewTarget target, ReviewFixSource source, Action close)
        : base(context, source.Lines.Count > 0 ? "Comment on a line" : Labels.ReviewFixHeading, close)
    {
        (_target, _source, _at, Text) = (target, source, source.At, source.Text);
        Previous = new PhoneCommand(() => Go(-1));
        Next = new PhoneCommand(() => Go(1));
        SendTask = new PhoneCommand(() => Busy(Fix));
        Post = new PhoneCommand(() => Busy(Comment));
    }

    /// <summary>Gets what the finding is about.</summary>
    public string About => UntrustedText.Line(_source.Title);

    public bool IsLine => Line is not null;

    public string BodyLabel => IsLine ? "Your comment" : Labels.ReviewFixWhatNeeds;

    /// <summary>Gets the chosen line's number and what happened to it, in words.</summary>
    public string LineName => Line is not { } line ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $"Line {line.Number}{(line.IsAdded ? ", added" : line.IsRemoved ? ", removed" : string.Empty)}");

    public string LineText => Line is { } line ? $"{(line.Sign.Length == 0 ? " " : line.Sign)} {UntrustedText.Line(line.Text)}" : string.Empty;

    public bool HasPrevious => _at > 0 && IsFree;

    public bool HasNext => _at < _source.Lines.Count - 1 && IsFree;

    /// <summary>Gets or sets what needs fixing.</summary>
    public string Text
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            Changed();
        }
    }

    public string Counter => string.Create(CultureInfo.InvariantCulture, $"{Text.Length:N0} of {Limit:N0}");

    public bool CanSend => IsReady && !IsSent && Text.Trim().Length > 0 && Text.Length <= Limit;

    /// <summary>Gets a value indicating whether GitHub takes a comment here: it does on a line of the new file.</summary>
    public bool CanPost => CanSend && Line is { IsRemoved: false };

    /// <summary>Gets a value indicating whether everything arrived, so the sheet has only its answer to show.</summary>
    public bool IsSent
    {
        get;
        private set
        {
            Set(ref field, value);
            Changed();
        }
    }

    public string GoesTo => Labels.ReviewFixGoesTo(_target.Branch) + ".";

    public PhoneCommand Previous { get; }

    public PhoneCommand Next { get; }

    public PhoneCommand SendTask { get; }

    public PhoneCommand Post { get; }

    protected override bool IsDirty => !IsSent && !string.Equals(Text.Trim(), _source.Text.Trim(), StringComparison.Ordinal);

    // why: a task that is half sent belongs to the line it was made for
    private bool IsFree => IsReady && !IsSent && _item is null;

    private ReviewDiffLineViewModel? Line => _source.Lines.Count > 0 ? _source.Lines[_at] : null;

    protected override void Changed()
    {
        string[] names = [nameof(Counter), nameof(CanSend), nameof(CanPost), nameof(HasPrevious), nameof(HasNext), nameof(LineName), nameof(LineText)];
        foreach (var name in names)
        {
            OnChanged(name);
        }
    }

    private void Go(int by)
    {
        if (IsFree)
        {
            _at = Math.Clamp(_at + by, 0, Math.Max(0, _source.Lines.Count - 1));
            Changed();
        }
    }

    private async Task Fix()
    {
        var line = Line;
        var side = line is null ? null : line.IsRemoved ? "old" : "new";
        var send = new ReviewFixSend(_source.Kind, Text.Trim(), _target.Head, _source.SourceId, line is null ? null : _source.Title, line?.Number, side, _item);
        var sent = await Context.Api.SendReviewFix(Context.Address(), _target.Repo, _target.Number, send, CancellationToken.None).ConfigureAwait(true);
        if (sent.IsError)
        {
            Problem = Failed(sent.Error);
            return;
        }

        _item = sent.Value.ItemId;
        if ((sent.Value.PostError ?? sent.Value.FileError) is { Length: > 0 } half)
        {
            // why: sent again with the item it made, Sindri finishes that one and makes no second
            Problem = $"{UntrustedText.Block(half)} Send again finishes it.";
            return;
        }

        Said = Went(sent.Value);
        IsSent = true;
    }

    private string Went(ReviewFixSent sent) => !sent.Posted
        ? Labels.ReviewFixItemOnlyOutcome(UntrustedText.Line(_target.Author), _target.Branch)
        : string.Equals(sent.Went, "session", StringComparison.Ordinal)
            ? Labels.ReviewFixSession(_target.Branch, sent.Session ?? string.Empty)
            : Labels.ReviewFixWaiting(_target.Branch);

    private async Task Comment()
    {
        // why: taken before the owner check, so that nothing meanwhile changes what the yes is for
        if (Line is not { IsRemoved: false } line)
        {
            return;
        }

        var text = Text.Trim();
        var send = new ReviewFindingSend(_target.Head, _source.Title, line.Number, text, text);
        var where = string.Create(CultureInfo.InvariantCulture, $"Comment on line {line.Number} of {Path.GetFileName(_source.Title)}");
        if (!await Confirmed(new WriteTarget(_target.Ref, ReviewWords.Short(_target.Head), where)).ConfigureAwait(true))
        {
            return;
        }

        var posted = await Context.Api.PostReviewFinding(Context.Address(), _target.Repo, _target.Number, send, CancellationToken.None).ConfigureAwait(true);
        if (posted.IsError)
        {
            Problem = Failed(posted.Error);
        }
        else if (posted.Value.Unsure)
        {
            Problem = "GitHub didn't answer, so your comment may be there. Your text is still here. Sending the same text again never posts it twice.";
        }
        else
        {
            Said = posted.Value.Already ? "This comment was already on GitHub." : "Your comment is on GitHub.";
            IsSent = true;
        }
    }
}
