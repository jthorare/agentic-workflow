using System.Globalization;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Api.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>
/// Approve, request changes or comment. The pull request, the commit, the verdict and the text are fixed before the phone asks for its owner. When new commits
/// came meanwhile, the text stays and nothing can be sent until the person has gone back to look at them.
/// </summary>
internal sealed class ReviewSubmitSheetViewModel : ReviewSheet
{
    internal const int Limit = 8000;

    private readonly Func<Task> _reload;
    private readonly Action _look;
    private readonly Action<string> _sent;
    private ReviewTarget _target;
    private (SubmitPullReviewSend Asked, string Id)? _last;
    private ReviewVerdict _verdict;

    /// <summary>The form of one pull request. It lives as long as the pull request's page, so its text outlives a fold and a dropped link.</summary>
    /// <param name="context">The computer.</param>
    /// <param name="target">The commit on the screen.</param>
    /// <param name="close">Takes the sheet off.</param>
    /// <param name="done">Reads the page again, shows the diff, and says over the page what was sent.</param>
    internal ReviewSubmitSheetViewModel(PhoneTabContext context, ReviewTarget target, Action close, (Func<Task> Reload, Action Look, Action<string> Sent) done)
        : base(context, "Review " + target.Ref, close)
    {
        (_target, (_reload, _look, _sent)) = (target, done);
        _verdict = target.IsYours ? ReviewVerdict.Comment : ReviewVerdict.Approve;
        Submit = new PhoneCommand(() => Busy(Send));
        Look = new PhoneCommand(() =>
        {
            Close();
            _look();
        });
        ShowVerdicts();
    }

    /// <summary>Gets the verdicts GitHub takes from this person.</summary>
    public IReadOnlyList<PhoneChoice> Verdicts { get; private set => Set(ref field, value); } = [];

    public bool IsYours => _target.IsYours;

    /// <summary>Gets which commit the review is for.</summary>
    public string At => $"{_target.Branch} at {ReviewWords.Short(_target.Head)}";

    /// <summary>Gets or sets the review's text.</summary>
    public string Body
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            Changed();
        }
    } = string.Empty;

    public string Counter => string.Create(CultureInfo.InvariantCulture, $"{Body.Length:N0} of {Limit:N0}");

    public string BodyLabel => _verdict == ReviewVerdict.Approve ? "Comment (optional)" : "Comment";

    public string SubmitLabel => IsBusy ? "Sending…" : Word(_verdict);

    public bool CanSubmit => IsReady && !IsMoved && (_verdict == ReviewVerdict.Approve || Body.Trim().Length > 0) && Body.Length <= Limit;

    /// <summary>Gets a value indicating whether the branch moved on: the text is for a commit that is not the newest.</summary>
    public bool IsMoved
    {
        get;
        private set
        {
            Set(ref field, value);
            Changed();
        }
    }

    public PhoneCommand Submit { get; }

    /// <summary>Gets what closes the sheet with its text kept and shows the new commits.</summary>
    public PhoneCommand Look { get; }

    protected override bool IsDirty => Body.Trim().Length > 0;

    /// <summary>The sheet opens again, over the commit that is on the screen now.</summary>
    /// <param name="target">That commit.</param>
    internal void Open(ReviewTarget target)
    {
        (_target, Problem, Said, IsMoved) = (target, null, null, false);
        OnChanged(nameof(At));
    }

    internal void Choose(ReviewVerdict verdict)
    {
        _verdict = _target.IsYours ? ReviewVerdict.Comment : verdict;
        ShowVerdicts();
        Changed();
    }

    protected override void Drop()
    {
        base.Drop();
        Body = string.Empty;
    }

    protected override void Changed()
    {
        foreach (var name in (string[])[nameof(Counter), nameof(BodyLabel), nameof(SubmitLabel), nameof(CanSubmit)])
        {
            OnChanged(name);
        }
    }

    private static string Word(ReviewVerdict verdict) => verdict switch
    {
        ReviewVerdict.Approve => "Approve",
        ReviewVerdict.RequestChanges => "Request changes",
        ReviewVerdict.Comment => "Send comment",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, message: null),
    };

    private static string Wire(ReviewVerdict verdict) => verdict switch
    {
        ReviewVerdict.Approve => "approve",
        ReviewVerdict.RequestChanges => "request_changes",
        ReviewVerdict.Comment => "comment",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, message: null),
    };

    private void ShowVerdicts()
    {
        ReviewVerdict[] open = _target.IsYours ? [ReviewVerdict.Comment] : [ReviewVerdict.Approve, ReviewVerdict.RequestChanges, ReviewVerdict.Comment];
        Verdicts = [.. open.Select(v => new PhoneChoice(v == ReviewVerdict.Comment ? "Comment" : Word(v), v == _verdict, new PhoneCommand(() => Choose(v))))];
    }

    private async Task Send()
    {
        // why: taken before the owner check, so that neither a read nor a tap meanwhile changes what the yes is for
        var (target, verdict, send) = (_target, _verdict, Asked());
        if (!await Confirmed(new WriteTarget(target.Ref, ReviewWords.Short(target.Head), Word(verdict))).ConfigureAwait(true))
        {
            return;
        }

        var sent = await Context.Api.SubmitPullReview(Context.Address(), target.Repo, target.Number, send, CancellationToken.None).ConfigureAwait(true);
        if (!sent.IsError)
        {
            _last = null;
            Drop();
            Close();
            _sent(sent.Value.Already ? "This review was already on GitHub." : Done(verdict, target.Ref));
            await _reload().ConfigureAwait(true);
            return;
        }

        Problem = Failed(sent.Error);
        if (ReviewSubmitErrors.IsHeadMoved(sent.Error))
        {
            Problem = "New commits were pushed, so nothing was sent. Your text is kept. Look at the new commits, then tap Review again.";
            IsMoved = true;
            await _reload().ConfigureAwait(true);
        }
    }

    // The same review sent again after a lost answer keeps its id, so GitHub gets it once.
    private SubmitPullReviewSend Asked()
    {
        var asked = new SubmitPullReviewSend(_target.Head, Wire(_verdict), Body.Trim());
        if (_last is not { } last || last.Asked != asked)
        {
            _last = (asked, Guid.NewGuid().ToString("D"));
        }

        return asked with { ClientRequestId = _last.Value.Id };
    }

    private static string Done(ReviewVerdict verdict, string pr) => verdict switch
    {
        ReviewVerdict.Approve => $"You approved {pr}.",
        ReviewVerdict.RequestChanges => $"You requested changes on {pr}.",
        ReviewVerdict.Comment => $"Your comment is on {pr}.",
        _ => throw new ArgumentOutOfRangeException(nameof(verdict), verdict, message: null),
    };
}
