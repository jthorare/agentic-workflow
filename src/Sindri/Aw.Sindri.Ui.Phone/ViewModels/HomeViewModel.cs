using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The frame of a connected computer: its tabs, and the banner that dims them whenever the link isn't up. Old content is never shown as live.</summary>
internal sealed class HomeViewModel : ObservableObject
{
    private readonly LiveReads? _live;
    private readonly Func<bool>? _hasNetwork;
    private LinkState _state = LinkState.Idle;
    private bool _away;

    /// <summary>The frame.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="retry">What Retry does.</param>
    /// <param name="computers">Goes to the computers.</param>
    /// <param name="pages">Makes the tabs, from what puts a sheet over them. Null in a screen with no link.</param>
    /// <param name="live">Makes what keeps the tabs current, from what reads them all.</param>
    /// <param name="banner">Whether the phone has a network now, for the banner's words. Null: it has.</param>
    internal HomeViewModel(Computer computer, Func<Task> retry, Action computers, Func<Action<PhonePage>, IReadOnlyList<PhonePage>>? pages = null, Func<Func<Task<long>>, LiveReads>? live = null, AwayBanner? banner = null)
    {
        _hasNetwork = banner?.HasNetwork;
        Pages = pages?.Invoke(Open) ?? [];
        _live = live?.Invoke(ReadAll);
        foreach (var page in Pages)
        {
            // The badge counts what the tab holds; it asks Sindri nothing of its own.
            page.Model.PropertyChanged += (_, e) =>
            {
                if (string.Equals(e.PropertyName, nameof(IPhoneTab.Badge), StringComparison.Ordinal))
                {
                    OnChanged(nameof(Tabs));
                }
            };
        }

        Tab = Pages.Count > 0 ? Pages[0].Label : string.Empty;
        (Computer, Retry, OpenComputers, CloseSheet) = (computer, new PhoneCommand(retry), new PhoneCommand(computers), new PhoneCommand(() => Sheet = null));
    }

    // One of the tabs comes up as the tab it is; any other page lies over them.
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

            OnChanged(nameof(Tabs));
            OnChanged(nameof(Title));
            Tell();
            Refresh();
        }
    } = string.Empty;

    /// <summary>Gets the tabs.</summary>
    public IReadOnlyList<TabItem> Tabs => [.. Pages.Select(p => new TabItem(p.Label, p.IsShown, new PhoneCommand(() => Tab = p.Label), p.Model.Badge, p.Icon))];

    /// <summary>Gets the tab's title.</summary>
    public string Title => Tab;

    /// <summary>Gets a value indicating whether the link is up.</summary>
    public bool IsLive => _state.Phase == LinkPhase.Connected;

    /// <summary>Gets the banner, or null while the link is up.</summary>
    public string? Banner => _state switch
    {
        { Phase: LinkPhase.Connected } => null,
        { Phase: LinkPhase.Idle } => PhoneLabels.NotConnected,
        { Phase: LinkPhase.Failed, Failure: LinkFailure.Unreachable } when _hasNetwork?.Invoke() == false => PhoneLabels.NoNetwork,
        { Phase: LinkPhase.Failed, Failure: LinkFailure.ConnectionLost } => PhoneLabels.Lost(_state.Detail),
        { Phase: LinkPhase.Failed, Failure: { } failure } => PhoneLabels.Lost(FailureText.Short(failure)),
        _ => PhoneLabels.Reconnecting(Name),
    };

    /// <summary>Gets the banner's colour.</summary>
    public PhoneTone BannerTone => CanRetry ? PhoneTone.Error : PhoneTone.Warning;

    /// <summary>Gets a value indicating whether nothing tries by itself any more.</summary>
    public bool CanRetry => _state.Phase is LinkPhase.Failed or LinkPhase.Idle;

    /// <summary>Gets what Retry does.</summary>
    public PhoneCommand Retry { get; }

    /// <summary>Gets a value indicating whether the banner has a button.</summary>
    public bool OffersRetry => CanRetry;

    /// <summary>Gets the button's words.</summary>
    public string RetryLabel => "Retry";

    /// <summary>Gets a value indicating whether a try runs.</summary>
    public bool IsTrying => false;

    /// <summary>Gets what the computer's pill does.</summary>
    public PhoneCommand OpenComputers { get; }

    /// <summary>Follows the link.</summary>
    /// <param name="state">Where it stands.</param>
    internal void Follow(LinkState state)
    {
        var was = IsLive;
        _state = state;
        foreach (var name in (string[])[nameof(IsLive), nameof(Banner), nameof(BannerTone), nameof(CanRetry)])
        {
            OnChanged(name);
        }

        if (IsLive != was)
        {
            Listen();
            Tell();
        }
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
        Listen();
        Tell();
    }

    // A sheet covers the tabs, so the tab under it is not seen.
    private void Tell()
    {
        var live = IsLive && !_away;
        foreach (var page in Pages)
        {
            page.Tell(live && Sheet is null && page.IsShown);
        }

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

        return followed.Model.Head ?? 0;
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
