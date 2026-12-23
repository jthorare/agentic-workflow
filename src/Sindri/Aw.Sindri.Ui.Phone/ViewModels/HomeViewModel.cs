using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The frame of a connected computer: its tabs, and the banner that dims them whenever the link isn't up. Old content is never shown as live.</summary>
internal sealed class HomeViewModel : ObservableObject
{
    private static readonly (PhoneTab Tab, string Label)[] _labels =
        [(PhoneTab.Boards, "Boards"), (PhoneTab.NeedsYou, "Needs You"), (PhoneTab.LiveWall, "Live Wall"), (PhoneTab.Mate, "Mate"), (PhoneTab.Quota, "Quota")];

    private LinkState _state = LinkState.Idle;

    /// <summary>The frame.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="retry">What Retry does.</param>
    /// <param name="computers">Goes to the computers.</param>
    /// <param name="needsYou">The Needs You tab, or null in a screen with no link.</param>
    /// <param name="boards">The Boards tab, or null in a screen with no link.</param>
    internal HomeViewModel(Computer computer, Func<Task> retry, Action computers, NeedsYouViewModel? needsYou = null, BoardsViewModel? boards = null)
    {
        (NeedsYou, Boards) = (needsYou, boards);
        (Computer, Retry, OpenComputers) = (computer, new PhoneCommand(retry), new PhoneCommand(computers));
    }

    /// <summary>Gets the computer.</summary>
    internal Computer Computer { get; }

    /// <summary>Gets the Needs You tab.</summary>
    public NeedsYouViewModel? NeedsYou { get; }

    /// <summary>Gets a value indicating whether the Needs You tab shows.</summary>
    public bool ShowsNeedsYou => NeedsYou is not null && Tab == PhoneTab.NeedsYou;

    /// <summary>Gets the Boards tab.</summary>
    public BoardsViewModel? Boards { get; }

    /// <summary>Gets a value indicating whether the Boards tab shows.</summary>
    public bool ShowsBoards => Boards is not null && Tab == PhoneTab.Boards;

    /// <summary>Gets a value indicating whether the shown tab isn't built yet.</summary>
    public bool ShowsLater => !ShowsNeedsYou && !ShowsBoards;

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
            OnChanged(nameof(ShowsLater));
            Refresh();
        }
    }

    /// <summary>Gets the tabs.</summary>
    public IReadOnlyList<TabItem> Tabs => [.. _labels.Select(l => new TabItem(l.Tab, l.Label, l.Tab == Tab, new PhoneCommand(() => Tab = l.Tab)))];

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

        if (IsLive && !was)
        {
            Refresh();
        }
    }

    // The tab reads when it comes up and when the link is back.
    private void Refresh()
    {
        if (IsLive)
        {
            (ShowsNeedsYou ? NeedsYou?.Reload : ShowsBoards ? Boards?.Reload : null)?.Execute(parameter: null);
        }
    }
}
