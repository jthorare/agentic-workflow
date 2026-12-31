using System.Diagnostics.CodeAnalysis;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The Workshop in the shell (<see cref="ShellViewModel"/>, continued; issue 7046). It is not a tab: the palette and System's Workshop link open it.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The Workshop page.</summary>
    public WorkshopPageViewModel Workshop { get; private set; }

    /// <summary>True on the Workshop.</summary>
    public bool IsWorkshop => CurrentPage == PageId.Workshop;

    private static readonly TimeSpan _portsWithin = TimeSpan.FromSeconds(5);

    private bool _windowShown = true;
    private Uri? _portsOf;

    /// <summary>Says whether the window shows: a hidden window holds no web page.</summary>
    /// <param name="shown">Whether it shows.</param>
    internal void WindowShown(bool shown)
    {
        _windowShown = shown;
        ShowWorkshop();
    }

    [MemberNotNull(nameof(Workshop))]
    private void InitWorkshop(IWebEngine? engine)
    {
        var trying = new TryItViewModel(_api, Health.ApiUrl, _clock) { BackToCard = () => _ = OpenBoard(), OpenCard = OpenLinkedCard };
        Workshop = new WorkshopPageViewModel(engine, _clock, () => Health.ApiUrl())
        {
            ReadOwnPorts = ReadOwnPorts,
            TryIt = trying,
            Marking = new FaultMarkViewModel(_api, Health.ApiUrl, OpenWebPage, _clock) { OpenCard = OpenLinkedCard },
            Xray = new WorkshopXrayViewModel(_api, Health.ApiUrl, () => Workshop?.CurrentAddress),
        };
        (trying.ShowPage, trying.ClosePage) = (Workshop.ShowApp, Workshop.Clear);
        Health.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(Health.Api), StringComparison.Ordinal))
            {
                _ = ReadOwnPorts();   // a page that opened while Sindri didn't run
            }
        };
        PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(IsWorkshop), StringComparison.Ordinal))
            {
                ShowWorkshop();
            }
        };
    }

    // "Try it" on a card (issue 7050): the Workshop opens, and the card's app starts there
    private void TryCard(BoardCardViewModel card)
    {
        var boardId = Board.CurrentBoardId();
        Workshop.Marking?.PreferBoard(boardId);
        GoTo(PageId.Workshop);
        _ = Workshop.TryIt?.Open(new TryTarget(card.Id, card.Title, card.WorktreeIds, card.SessionIds, ProfileRepoName(Board.Repo), boardId));
    }

    private static string? ProfileRepoName(string? slug)
    {
        var trimmed = slug?.Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        var slash = trimmed.LastIndexOf('/');
        return slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
    }

    private IMarkablePage? OpenWebPage() => Workshop.Page as IMarkablePage;

    // Read at each address that opens: the port can change while Sindri runs. A failed read leaves the port of the same Sindri as it was.
    private async Task<bool> ReadOwnPorts()
    {
        if (State is ShellState.NotRunning)
        {
            return true;   // nothing of Sindri answers at any address
        }

        if (Health.ApiUrl() is not { } url)
        {
            return false;
        }

        if (await RemotePort(url).ConfigureAwait(true) is { } port)
        {
            _portsOf = url;
            Workshop.SetRemotePort(port);
        }

        return url.Equals(_portsOf);
    }

    // 0 for an older Sindri, which has no such port; null when the read failed.
    private async Task<int?> RemotePort(Uri url)
    {
        using var limit = new CancellationTokenSource(_portsWithin, _clock);
        try
        {
            var status = await _api.RemoteStatus(url, limit.Token).ConfigureAwait(true);
            return !status.IsError ? status.Value.RemotePort : OlderSindri.IsNotServed(status.Error) ? 0 : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private void ShowWorkshop() => Workshop.SetShown(IsWorkshop && _windowShown);
}
