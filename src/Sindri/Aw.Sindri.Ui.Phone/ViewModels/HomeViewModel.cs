using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The frame of a connected computer: its tabs, and the banner that dims them whenever the link isn't up. Old content is never shown as live.</summary>
internal sealed partial class HomeViewModel : ObservableObject
{
    private readonly LiveReads? _live;
    private readonly AwayBanner _banner;
    private LinkState _state = LinkState.Idle;
    private bool _away;

    /// <summary>The frame.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="retry">What Retry does.</param>
    /// <param name="computers">Goes to the computers.</param>
    /// <param name="pages">Makes the tabs, from what puts a sheet over them. Null in a screen with no link.</param>
    /// <param name="live">Makes what keeps the tabs current, from what reads them all.</param>
    /// <param name="banner">What the line over the tabs says while the link is away. Null: one with a network, the system's clock and no try of its own.</param>
    internal HomeViewModel(Computer computer, Func<Task> retry, Action computers, Func<Action<PhonePage>, IReadOnlyList<PhonePage>>? pages = null, Func<Func<Task<long>>, LiveReads>? live = null, AwayBanner? banner = null)
    {
        _banner = banner ?? new AwayBanner();
        _banner.Long = Redraw;
        Pages = pages?.Invoke(Open) ?? [];
        _live = live?.Invoke(ReadAll);
        foreach (var page in Pages)
        {
            WatchPage(page);
        }

        Tab = Pages.Count > 0 ? Pages[0].Label : string.Empty;
        (Computer, OpenComputers, CloseSheet) = (computer, new PhoneCommand(computers), new PhoneCommand(() => Sheet = null));
        Retry = new PhoneCommand(() => RunRetry(retry));
        Retry.CanExecuteChanged += (_, _) => Redraw();
    }

    private void WatchPage(PhonePage page) => page.Model.PropertyChanged += (_, e) =>
    {
        // The badge counts what the tab holds; it asks Sindri nothing of its own.
        if (string.Equals(e.PropertyName, nameof(IPhoneTab.Badge), StringComparison.Ordinal))
        {
            TabsChanged();
        }

        if (string.Equals(e.PropertyName, nameof(IPhoneTab.Tools), StringComparison.Ordinal))
        {
            OnChanged(nameof(HasTools));
        }
    };

    // why: a link that is being made again has its own loop; a second call beside it would be refused, so it is told to try now
    private Task RunRetry(Func<Task> retry) => CanRetry ? retry() : _banner.OffersStart ? _banner.Start() : _banner.TryNow();

    // One of the tabs comes up as the tab it is; any other page lies over them.
    internal void Navigate(PhoneTabId id)
    {
        if (Pages.FirstOrDefault(p => p.Id == id) is not { } page)
        {
            NavigationNotice = "That page is no longer available.";
            return;
        }

        NavigationNotice = null;
        Open(page);
    }

    private void Open(PhonePage page)
    {
        if (Pages.Contains(page))
        {
            (Sheet, Tab) = (null, page.Label);
        }
        else
        {
            Sheet = page;
        }
    }

    /// <summary>Gets the computer.</summary>
    internal Computer Computer { get; }

    /// <summary>Gets the clock the link's time away is read from.</summary>
    internal TimeProvider Clock => _banner.Clock;

    /// <summary>Gets or sets what measures the tabs' views now; the view sets it. A page learns the screen's width from its view, so this runs before one comes up.</summary>
    internal Action LayOut { get; set; } = static () => { };

    /// <summary>Gets the tabs' pages; one of them shows.</summary>
    public IReadOnlyList<PhonePage> Pages { get; }

    /// <summary>Gets the page over the tabs, or null.</summary>
    public PhonePage? Sheet
    {
        get;
        private set
        {
            var old = field;
            value?.IsShown = true;
            Set(ref field, value);
            OnChanged(nameof(HasSheet));
            if (old is not null && old != value)
            {
                old.Tell(on: false);
                (old.Model as IDisposable)?.Dispose();
            }

            Tell();
            if (IsLive)
            {
                value?.Model.Reload.Execute(parameter: null);
            }
        }
    }

    /// <summary>Gets a value indicating whether a page lies over the tabs.</summary>
    public bool HasSheet => Sheet is not null;

    /// <summary>Gets what takes the page off again.</summary>
    public PhoneCommand CloseSheet { get; }

    /// <summary>Gets the computer's name.</summary>
    public string Name => Computer.Name;

    /// <summary>Gets or sets the label of the tab that shows.</summary>
    internal string Tab
    {
        get;
        set
        {
            Set(ref field, value);
            foreach (var page in Pages)
            {
                page.IsShown = string.Equals(page.Label, value, StringComparison.Ordinal);
            }

            TabsChanged();
            OnChanged(nameof(Title));
            OnChanged(nameof(HasTools));
            Tell();
            Refresh();
        }
    } = string.Empty;

    /// <summary>Gets the tab's title.</summary>
    public string Title => Tab;

    /// <summary>Gets a value indicating whether the tab that shows has buttons for the row of its name.</summary>
    public bool HasTools => Shown?.Model.Tools is not null;

    /// <summary>Gets a value indicating whether the link is up.</summary>
    public bool IsLive => _state.Phase == LinkPhase.Connected;

    /// <summary>Gets the banner, or null while the link is up.</summary>
    public string? Banner => _banner.Words(Name);

    /// <summary>Gets when the next try is, or null. Apart from the banner's words, so that a screen reader is not told each second.</summary>
    public string? NextTry => _banner.NextTry();

    /// <summary>Gets the banner's colour.</summary>
    public PhoneTone BannerTone => CanRetry ? PhoneTone.Error : PhoneTone.Warning;

    /// <summary>Gets a value indicating whether nothing tries by itself any more.</summary>
    public bool CanRetry => _state.Phase is LinkPhase.Failed or LinkPhase.Idle;

    /// <summary>Gets a value indicating whether the banner has a button: nothing tries by itself, or the tries have gone on for long.</summary>
    public bool OffersRetry => CanRetry || (_banner.Late && !IsLive);

    /// <summary>Gets the button's words.</summary>
    public string RetryLabel => IsTrying ? PhoneLabels.Trying : CanRetry ? "Retry" : _banner.OffersStart ? "Start Sindri" : "Try again";

    /// <summary>Gets a value indicating whether a tap's try, or a call of the link, is running: the button waits for it.</summary>
    public bool IsTrying => !Retry.CanExecute(parameter: null)
        || _state.Phase is LinkPhase.Reaching or LinkPhase.SigningIn or LinkPhase.InstallingKey or LinkPhase.CheckingSindri or LinkPhase.Pairing or LinkPhase.OpeningPort;

    /// <summary>Gets what the button does.</summary>
    public PhoneCommand Retry { get; }

    /// <summary>Gets what the computer's pill does.</summary>
    public PhoneCommand OpenComputers { get; }

    /// <summary>Follows the link.</summary>
    /// <param name="state">Where it stands.</param>
    internal void Follow(LinkState state)
    {
        var was = IsLive;
        _state = state;
        _banner.Follow(state);
        Redraw();

        if (IsLive != was)
        {
            Listen();
        }

        Tell();   // why: a link that closed for good takes the kept pictures, and IsLive doesn't move then
    }

    /// <summary>Takes a page off that lies over the tabs, when this computer's frame goes for good.</summary>
    internal void Drop()
    {
        Away(away: true);
        Sheet = null;
    }

    /// <summary>The app left the screen, or came back.</summary>
    /// <param name="away">True while it is not on the screen.</param>
    internal void Away(bool away)
    {
        _away = away;
        _banner.Away(away);
        Redraw();
        Listen();
        Tell();
    }

    /// <summary>Tells the view to read the link's words again.</summary>
    internal void Redraw()
    {
        foreach (var name in (string[])[nameof(IsLive), nameof(Banner), nameof(NextTry), nameof(BannerTone), nameof(CanRetry), nameof(OffersRetry), nameof(RetryLabel), nameof(IsTrying)])
        {
            OnChanged(name);
        }
    }

    // A sheet covers the tabs, so the tab under it is not seen.
    private void Tell()
    {
        var up = Reached();
        var live = up && !_away;
        var waiting = !up && !_away && _state.Phase != LinkPhase.Idle;
        if (live)
        {
            // why: a page that was folded while it was off the screen would still count the old width, and dial for it
            LayOut();
        }

        foreach (var page in Pages)
        {
            var seen = Sheet is null && page.IsShown;
            page.Model.Keep(waiting && seen);
            page.Tell(live && seen);
        }

        Sheet?.Model.Keep(waiting);
        Sheet?.Tell(live);
    }

    private void Listen()
    {
        if (IsLive && !_away)
        {
            _live?.Start();
        }
        else
        {
            _live?.Stop();
        }
    }

    // How far the page the live reads follow holds. It is read whichever tab shows: its badge counts it. The tab that shows is read with it; when only that read
    // fails, it is made again alone, so a board that can't be read holds up no question.
    private async Task<long> ReadAll()
    {
        if (Pages.FirstOrDefault(static p => p.Model.Head is not null) is not { } followed)
        {
            return 0;
        }

        await followed.Model.Reload.Fresh().ConfigureAwait(true);
        if (Shown != followed)
        {
            await ReadShown().ConfigureAwait(true);
            if (followed.Model.Problem is null && Shown?.Model.Problem is not null)
            {
                _live?.Retry(RetryShown);
            }
        }

        // why: after a failed read the head is an older read's: the stream would open behind a page that nothing reads again until an event comes
        return followed.Model.Problem is null ? followed.Model.Head ?? 0 : LiveReads.NotRead;
    }

    private PhonePage? Shown => Pages.FirstOrDefault(static p => p.IsShown);

    private Task ReadShown() => Shown?.Model.Reload.Fresh() ?? Task.CompletedTask;

    // Someone may have read it meanwhile, or gone to another tab.
    private async Task<bool> RetryShown()
    {
        if (Shown?.Model.Problem is not null)
        {
            await ReadShown().ConfigureAwait(true);
        }

        return Shown?.Model.Problem is null;
    }

    // A tab also reads when it comes up.
    private void Refresh()
    {
        if (IsLive)
        {
            Shown?.Model.Reload.Execute(parameter: null);
        }
    }
}
