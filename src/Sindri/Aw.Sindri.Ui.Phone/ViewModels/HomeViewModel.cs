using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The frame of a connected computer: its tabs, and the banner that dims them whenever the link isn't up. Old content is never shown as live.</summary>
internal sealed class HomeViewModel : ObservableObject
{
    private static readonly (PhoneTab Tab, string Label)[] _labels =
        [(PhoneTab.Boards, "Boards"), (PhoneTab.NeedsYou, "Needs You"), (PhoneTab.LiveWall, "Live Wall")];

    private readonly LiveReads? _live;
    private LinkState _state = LinkState.Idle;
    private bool _away;

    /// <summary>The frame.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="retry">What Retry does.</param>
    /// <param name="computers">Goes to the computers.</param>
    /// <param name="needsYou">The Needs You tab, or null in a screen with no link.</param>
    /// <param name="boards">The Boards tab, or null in a screen with no link.</param>
    /// <param name="live">Makes what keeps the tabs current, from what reads them all.</param>
    /// <param name="wall">The Live Wall tab, or null.</param>
    internal HomeViewModel(Computer computer, Func<Task> retry, Action computers, NeedsYouViewModel? needsYou = null, BoardsViewModel? boards = null, Func<Func<Task<long>>, LiveReads>? live = null, PhoneWallViewModel? wall = null)
    {
        (NeedsYou, Boards, Wall) = (needsYou, boards, wall);
        _live = live?.Invoke(ReadAll);
        if (needsYou is not null)
        {
            // The badge counts what the tab holds; it asks Sindri nothing of its own.
            needsYou.PropertyChanged += (_, e) =>
            {
                if (string.Equals(e.PropertyName, nameof(NeedsYouViewModel.Cards), StringComparison.Ordinal))
                {
                    OnChanged(nameof(Tabs));
                }
            };
        }
        (Computer, Retry, OpenComputers) = (computer, new PhoneCommand(retry), new PhoneCommand(computers));
    }

    /// <summary>Gets the computer.</summary>
    internal Computer Computer { get; }

    /// <summary>Gets the Live Wall tab, or null when the app has no terminal to show (then the tab isn't listed).</summary>
    public PhoneWallViewModel? Wall { get; }

    /// <summary>Gets a value indicating whether the Live Wall tab shows.</summary>
    public bool ShowsWall => Wall is not null && Tab == PhoneTab.LiveWall;

    /// <summary>Gets the Needs You tab.</summary>
    public NeedsYouViewModel? NeedsYou { get; }

    /// <summary>Gets a value indicating whether the Needs You tab shows.</summary>
    public bool ShowsNeedsYou => NeedsYou is not null && Tab == PhoneTab.NeedsYou;

    /// <summary>Gets the Boards tab.</summary>
    public BoardsViewModel? Boards { get; }

    /// <summary>Gets a value indicating whether the Boards tab shows.</summary>
    public bool ShowsBoards => Boards is not null && Tab == PhoneTab.Boards;

    /// <summary>Gets the computer's name.</summary>
    public string Name => Computer.Name;

    /// <summary>Gets or sets the tab that shows.</summary>
    internal PhoneTab Tab
    {
        get;
        set
        {
            Set(ref field, value);
            OnChanged(nameof(Tabs));
            OnChanged(nameof(Title));
            OnChanged(nameof(ShowsNeedsYou));
            OnChanged(nameof(ShowsBoards));
            OnChanged(nameof(ShowsWall));
            WatchWall();
            Refresh();
        }
    }

    /// <summary>Gets the tabs.</summary>
    public IReadOnlyList<TabItem> Tabs => [.. _labels.Where(l => l.Tab != PhoneTab.LiveWall || Wall is not null).Select(l => new TabItem(l.Tab, l.Label, l.Tab == Tab, new PhoneCommand(() => Tab = l.Tab), Badge(l.Tab)))];

    /// <summary>Gets the tab's title.</summary>
    public string Title => _labels.First(l => l.Tab == Tab).Label;

    /// <summary>Gets a value indicating whether the link is up.</summary>
    public bool IsLive => _state.Phase == LinkPhase.Connected;

    /// <summary>Gets the banner, or null while the link is up.</summary>
    public string? Banner => _state switch
    {
        { Phase: LinkPhase.Connected } => null,
        { Phase: LinkPhase.Idle } => PhoneLabels.NotConnected,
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
        }
    }

    /// <summary>The app left the screen, or came back.</summary>
    /// <param name="away">True while it is not on the screen.</param>
    internal void Away(bool away)
    {
        _away = away;
        Listen();
    }

    private void Listen()
    {
        WatchWall();
        if (IsLive && !_away)
        {
            _live?.Start();
        }
        else
        {
            _live?.Stop();
        }
    }

    // The pane streams only while its tab is on screen, the app is in front and the link is up.
    private void WatchWall()
    {
        if (Wall is { } wall && ShowsWall && IsLive && !_away)
        {
            wall.Show();
        }
        else
        {
            Wall?.Hide();
        }
    }

    private string? Badge(PhoneTab tab) =>
        tab == PhoneTab.NeedsYou && NeedsYou is { Cards.Count: > 0 and var count } ? count.ToString(CultureInfo.InvariantCulture) : null;

    // Needs You is read whichever tab shows: the badge counts it.
    private async Task<long> ReadAll()
    {
        if (NeedsYou is null)
        {
            return 0;
        }

        await NeedsYou.Reload.Run().ConfigureAwait(true);
        if (ShowsBoards && Boards is not null)
        {
            await Boards.Reload.Run().ConfigureAwait(true);
        }

        if (Wall is { } wall && ShowsWall)
        {
            await wall.Refresh(CancellationToken.None).ConfigureAwait(true);
        }

        return NeedsYou.Head;
    }

    // A tab also reads when it comes up.
    private void Refresh()
    {
        if (IsLive)
        {
            (ShowsNeedsYou ? NeedsYou?.Reload : ShowsBoards ? Boards?.Reload : null)?.Execute(parameter: null);
            if (Wall is { } wall && ShowsWall)
            {
                _ = wall.Refresh(CancellationToken.None);
            }
        }
    }
}
