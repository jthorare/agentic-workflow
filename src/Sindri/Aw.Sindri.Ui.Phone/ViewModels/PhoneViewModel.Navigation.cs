using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed partial class PhoneViewModel
{
    private readonly Dictionary<Guid, DateTimeOffset> _seen = [];
    private PendingNavigation? _pending;
    private bool _waitsForPage;

    // A newer tap supersedes an older one, even when the older computer is still connecting.
    internal Task Navigate(PendingNavigation target)
    {
        var now = _ports.Clock.GetUtcNow();
        foreach (var old in _seen.Where(pair => pair.Value <= now).ToArray())
        {
            _ = _seen.Remove(old.Key);
        }

        if (target.Nonce == Guid.Empty || target.ComputerId == default || target.ExpiresAt > now + PendingNavigation.Lifetime ||
            !_seen.TryAdd(target.Nonce, now + PendingNavigation.Lifetime))
        {
            return Task.CompletedTask;
        }

        _pending = target;
        return ResumeNavigation();
    }

    private async Task ResumeNavigation()
    {
        if (!OnScreenAndOpen || _pending is not { } target)
        {
            return;
        }

        await _left.ConfigureAwait(true);
        if (!OnScreenAndOpen || _pending != target || Invalid(target))
        {
            return;
        }

        if (Busy(target) is { } why)
        {
            _waitsForPage = true;
            Notice(why);
            return;
        }

        if (Screen is not HomeViewModel home || home.Computer.Id != target.ComputerId)
        {
            await _screens.ConnectForNavigation(target.ComputerId).ConfigureAwait(true);
        }

        TryNavigate();
    }

    // Called again for every link transition, including reconnects and delayed trust answers.
    private void TryNavigate()
    {
        if (!OnScreenAndOpen || _pending is not { } target || Invalid(target) ||
            Session.Current?.Id != target.ComputerId || Session.State.Phase != LinkPhase.Connected ||
            Screen is not HomeViewModel { IsLive: true } home || home.Computer.Id != target.ComputerId)
        {
            return;
        }

        _pending = null;
        home.Navigate(target);
    }

    // What a person is typing, and a removal, stay. The tap is followed once that page is gone.
    private string? Busy(PendingNavigation target) => Screen switch
    {
        ComputerFormViewModel or RemoveComputerViewModel => PhoneLabels.NoticeWaits,
        HomeViewModel { HoldsAnswer: true } home when home.Computer.Id != target.ComputerId => PhoneLabels.NoticeWouldDrop(home.Computer),
        _ => Session.IsSigningInWithPassword ? PhoneLabels.NoticeWaits : null,
    };

    private void ResumeWaiting()
    {
        if (_waitsForPage && OnScreenAndOpen && (_pending is not { } target || Busy(target) is null))
        {
            _waitsForPage = false;
            ClearNotice.Execute(parameter: null);
            (Screen as HomeViewModel)?.ClearNotice.Execute(parameter: null);
            new PhoneCommand(ResumeNavigation).Execute(parameter: null);
        }
    }

    /// <summary>Whether the person already looks at what a notification is about, so that it needs no banner.</summary>
    internal bool Covers(ComputerId computer, PhoneTabId tab) =>
        OnScreenAndOpen && Screen is HomeViewModel { IsLive: true } home && home.Computer.Id == computer && home.Shows(tab);

    /// <summary>Says a line about a tap that leads nowhere, over whatever page is open.</summary>
    internal void Notice(string line)
    {
        if (Screen is HomeViewModel home)
        {
            home.NavigationNotice = line;
        }
        else
        {
            NavigationNotice = line;
            OnChanged(nameof(ShowsNotice));
        }
    }

    private bool Invalid(PendingNavigation target)
    {
        var reason = target.ExpiresAt <= _ports.Clock.GetUtcNow()
            ? "This link expired. Open the latest notification to try again."
            : _book.Find(target.ComputerId) is not { HasKey: true } ? "This computer is no longer paired." : null;
        if (reason is null)
        {
            return false;
        }

        _pending = null;
        Notice(reason);

        return true;
    }

    public string? NavigationNotice { get; private set => Set(ref field, value); }

    public bool ShowsNotice => OnScreenAndOpen && NavigationNotice is not null;

    public PhoneCommand ClearNotice => new(() =>
    {
        NavigationNotice = null;
        OnChanged(nameof(ShowsNotice));
    });
}
