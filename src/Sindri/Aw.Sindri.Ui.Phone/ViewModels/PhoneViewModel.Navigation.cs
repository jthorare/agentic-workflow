using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

internal sealed partial class PhoneViewModel
{
    private readonly Dictionary<Guid, DateTimeOffset> _seen = [];
    private PendingNavigation? _pending;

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
        home.Navigate(target.Tab);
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
        if (Screen is HomeViewModel home)
        {
            home.NavigationNotice = reason;
        }
        else
        {
            NavigationNotice = reason;
            OnChanged(nameof(ShowsNotice));
        }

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
