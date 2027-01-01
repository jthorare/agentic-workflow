using Aw.Kernel;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>
/// One pull request: what to read first, what Sindri checked, and the diff. It is the same object for as long as the tab lives, so a review that is being typed
/// survives a new read, a fold and a link that drops.
/// </summary>
internal sealed partial class PhoneReviewDetailViewModel : ObservableObject, IListed
{
    private readonly PhoneTabContext _context;
    private readonly ViewedFilesStore _store;
    private readonly Action<ReviewSheet?> _show;
    private readonly string _repo;
    private readonly int _number;
    private ReviewPage? _page;
    private ReviewSubmitSheetViewModel? _review;
    private int _generation;

    /// <summary>A pull request.</summary>
    /// <param name="context">The computer, and the ways to the other tabs.</param>
    /// <param name="pull">The pull request.</param>
    /// <param name="store">The viewed marks.</param>
    /// <param name="taps">Opens it from the list, and puts a sheet over the tab or takes it off.</param>
    internal PhoneReviewDetailViewModel(
        PhoneTabContext context,
        (string Repo, int Number) pull,
        ViewedFilesStore store,
        (PhoneCommand Open, Action<ReviewSheet?> Show) taps)
    {
        (_context, (_repo, _number), _store, _show) = (context, pull, store, taps.Show);
        Id = ReviewWords.Ref(_repo, _number);
        Row = new PhoneReviewRow(Id, taps.Open);
        Diff = new PhoneDiffViewModel(Comment, Keep);
        Parts = PartsNow();
        Reload = new PhoneCommand(Load);
        Review = new PhoneCommand(OpenReview);
        Merge = new PhoneCommand(OpenMerge);
        StartAgent = new PhoneCommand(() => _context.OpenStartAgent(_repo[(_repo.LastIndexOf('/') + 1)..], $"Review the pull request {Id}: {Title}"));
        AskMate = new PhoneCommand(() => _context.OpenMateWithPrompt(new($"About the pull request {Id}, {Title}: ")));
    }

    public string Id { get; }

    public string Title => Row.Title;

    public string Summary => Row.Summary;

    /// <summary>Gets its row in the list. The page says the same words first.</summary>
    public PhoneReviewRow Row { get; }

    public PhoneDiffViewModel Diff { get; }

    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets a value indicating whether there is a page to look at.</summary>
    public bool IsRead => _page is not null;

    /// <summary>Gets why the last read failed, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets that the page isn't the newest, or null.</summary>
    public string? Old { get; private set => Set(ref field, value); }

    /// <summary>Gets what the last send did, or null.</summary>
    public string? Said { get; private set => Set(ref field, value); }

    /// <summary>Gets the branch, its base and the commit, or an empty text.</summary>
    public string Where { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets a value indicating whether the page shows the newest commit of an open pull request, so that a send can name it.</summary>
    public bool CanSend { get; private set => Set(ref field, value); }

    /// <summary>Gets the pull request on GitHub, or null.</summary>
    public Uri? Address { get; private set => Set(ref field, value); }

    /// <summary>Gets why a web page didn't open.</summary>
    public LinkNote Link { get; } = new();

    public IReadOnlyList<PhoneChoice> Parts { get; private set => Set(ref field, value); }

    public ReviewPart Part { get; private set; }

    public bool IsGuide => Part == ReviewPart.Guide && IsRead;

    public bool IsPanels => Part == ReviewPart.Panels && IsRead;

    public bool IsDiff => Part == ReviewPart.Diff && IsRead;

    public PhoneCommand Reload { get; }

    public PhoneCommand Review { get; }

    public PhoneCommand Merge { get; }

    public PhoneCommand StartAgent { get; }

    public PhoneCommand AskMate { get; }

    /// <summary>It came onto the screen: what was never read, or failed, is read.</summary>
    internal void Appear()
    {
        if (_page is null || Problem is not null)
        {
            Reload.Execute(parameter: null);
        }
    }

    internal void Show(ReviewRowView row, bool isYours)
    {
        Row.Show(row, isYours, _context.Clock.GetUtcNow());
        if (_page is { } page && row.HeadSha is { Length: > 0 } head && !string.Equals(head, page.Pr.Head.Sha, StringComparison.Ordinal))
        {
            // why: a diff that changed by itself would move under the reader, so the person asks for it
            Age("New commits were pushed. Tap Reload to see them.");
        }

        OnChanged(nameof(Title));
        OnChanged(nameof(Summary));
    }

    internal void Turn(ReviewPart part)
    {
        Part = part;
        ShowPart();
    }

    /// <summary>Reads the page: the one Sindri kept first, and then the newest. An answer that a later read overtook is dropped.</summary>
    /// <returns>The task.</returns>
    internal async Task Load()
    {
        var generation = ++_generation;
        var isFirst = _page is null;
        (Problem, IsLoading) = (null, isFirst);
        var read = await Read(isFirst).ConfigureAwait(true);
        if (generation == _generation && isFirst && !read.IsError && read.Value.Offline is not null)
        {
            Show(read.Value);
            Age(Labels.ReviewReadingAgain + "…");
            read = await Read(cached: false).ConfigureAwait(true);
        }

        if (generation == _generation)
        {
            Settle(read);
        }
    }

    private Task<Result<ReviewPage>> Read(bool cached) => _context.Api.ReadReviewPage(_context.Address(), _repo, _number, cached, CancellationToken.None);

    private void Settle(Result<ReviewPage> read)
    {
        IsLoading = false;
        if (!read.IsError)
        {
            Show(read.Value);
            return;
        }

        Problem = ReviewWords.Failed(_context, read.Error);
        if (_page is not null)
        {
            Age("As last read. The newest commit isn't known.");
        }
    }

    private void Age(string why) => (Old, CanSend) = (why, false);

    private void Show(ReviewPage page)
    {
        _page = page;
        var (pr, now) = (page.Pr, page.Offline is null);
        if (Row.Chips.Count == 0)
        {
            Row.Show(pr);
        }

        Where = $"{UntrustedText.Line(pr.Head.Branch)} into {UntrustedText.Line(pr.Base)} at {pr.Head.Sha7}";
        Address = BoardText.HttpsLink(pr.Url);
        Old = page.Offline?.Text ?? page.Moving?.Text;
        CanSend = now && string.Equals(pr.State, "open", StringComparison.Ordinal);
        Diff.Show(page.Diff, pr.Head.Sha, _store.Of(_repo, _number, pr.Head.Sha));
        ShowGuide(page);
        ShowPanels(page);
        OnChanged(nameof(Title));
        OnChanged(nameof(Summary));
        OnChanged(nameof(IsRead));
        ShowPart();
    }

    private void ShowPart()
    {
        Parts = PartsNow();
        foreach (var name in (string[])[nameof(IsGuide), nameof(IsPanels), nameof(IsDiff)])
        {
            OnChanged(name);
        }
    }

    private PhoneChoice[] PartsNow() =>
        [.. Enum.GetValues<ReviewPart>().Select(p => new PhoneChoice(p.ToString(), p == Part, new PhoneCommand(() => Turn(p))))];

    private void Keep(IReadOnlyList<string> paths)
    {
        if (_page is { } page)
        {
            _store.Set(_repo, _number, page.Pr.Head.Sha, paths);
        }
    }
}
