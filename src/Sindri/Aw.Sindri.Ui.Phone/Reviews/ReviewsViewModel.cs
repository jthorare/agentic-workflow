using System.Globalization;
using Aw.Sindri.Contracts.Reviews;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Reviews;

/// <summary>
/// The Reviews tab: the pull requests that wait on the owner and the owner's own. One opens as its own page, beside the list on the open phone. What was read
/// stays on the screen while the link is gone.
/// </summary>
internal sealed partial class ReviewsViewModel : ObservableObject, IPhoneTab
{
    private readonly PhoneTabContext _context;
    private readonly ViewedFilesStore _store;
    private readonly List<PhoneReviewDetailViewModel> _shown = [];

    // Every pull request seen so far keeps its object, so a review typed on it is there when it shows again.
    private readonly Dictionary<string, PhoneReviewDetailViewModel> _known = new(StringComparer.Ordinal);
    private ReviewList? _list;
    private int _generation;

    /// <summary>The pull requests of one computer.</summary>
    /// <param name="context">The computer.</param>
    internal ReviewsViewModel(PhoneTabContext context)
    {
        _context = context;
        _store = new ViewedFilesStore(context.ChatFolder, context.Computer.Id.Value);
        Login = new ReviewLoginViewModel(context, Load);
        Panes = new ListDetail(_shown, pages: true) { Drawn = () => Open?.Appear() };
        Panes.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ListDetail.ListSpan), StringComparison.Ordinal))
            {
                MarkPicked();
            }
        };
        _turnWaiting = new PhoneCommand(() => Turn(yours: false));
        _turnYours = new PhoneCommand(() => Turn(yours: true));
        Reload = new PhoneCommand(Load);
        ShowChoices();
    }

    public ListDetail Panes { get; }

    public ReviewLoginViewModel Login { get; }

    /// <summary>Gets a value indicating whether Sindri has to know the owner's login first.</summary>
    public bool AsksLogin { get; private set => Set(ref field, value); }

    public bool IsLoading { get; private set => Set(ref field, value); }

    /// <summary>Gets why the last read failed, or null.</summary>
    public string? Problem { get; private set => Set(ref field, value); }

    /// <summary>Gets what is old or missing in the list, or null.</summary>
    public string? Missing { get; private set => Set(ref field, value); }

    public string? Badge { get; private set => Set(ref field, value); }

    public PhoneCommand Reload { get; }

    /// <summary>Gets the form that lies over the tab, or null.</summary>
    public ReviewSheet? Sheet { get; private set => Set(ref field, value); }

    // The pull request that is drawn now.
    private PhoneReviewDetailViewModel? Open => Panes.Beside is [PhoneReviewDetailViewModel open] ? open : null;

    /// <summary>Shows a pull request that another tab names, also one that waits on nobody here.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">Its number.</param>
    internal void OpenPr(string repo, int number)
    {
        if (!CloseSheet())
        {
            // why: words that are being typed are worth more than the jump; the sheet asks about them
            return;
        }

        var id = ReviewWords.Ref(repo, number);
        (_visitor, _repo) = ((repo, number), null);
        _isYours = Rows(yours: true).Any(r => Is(r, id)) && !Rows(yours: false).Any(r => Is(r, id));
        Show();
        Panes.Seek(id);
    }

    /// <summary>The sheet wants to close. Words typed in it keep it open until the person lets them go.</summary>
    /// <returns>Whether it is closed.</returns>
    internal bool CloseSheet()
    {
        if (Sheet?.MayClose() == false)
        {
            return false;
        }

        Sheet = null;
        return true;
    }

    internal async Task Load()
    {
        var generation = ++_generation;
        IsLoading = _list is null;
        var read = await _context.Api.Reviews(_context.Address(), CancellationToken.None).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        IsLoading = false;
        Problem = read.IsError ? ReviewWords.Failed(_context, read.Error) : null;
        if (!read.IsError)
        {
            Take(read.Value);
        }

        // why: a page whose read failed with the link is read again with it
        Open?.Appear();
    }

    private void Take(ReviewList list)
    {
        _list = list;
        AsksLogin = list.LoginPrompt is not null;
        Login.Show(list.LoginPrompt);
        string?[] notes = [list.Stale?.Text, list.Notice, list.Unread is { Count: > 0 } unread ? "Not read: " + string.Join(", ", unread) : null];
        var said = string.Join('\n', notes.OfType<string>().Where(static n => n.Length > 0).Select(UntrustedText.Line));
        Missing = said.Length == 0 ? null : said;
        Badge = list.WaitingCount > 0 ? list.WaitingCount.ToString(CultureInfo.InvariantCulture) : null;
        Show();
    }
}
