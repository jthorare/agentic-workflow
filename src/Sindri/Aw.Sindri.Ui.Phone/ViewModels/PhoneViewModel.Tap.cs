using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A tap on a notification waits until the app is on the screen and the lock is passed.</summary>
internal sealed partial class PhoneViewModel
{
    private InstallId? _tap;

    /// <summary>The person tapped a notification.</summary>
    /// <param name="note">The word the notification carries: the computer's install id. Anything else is ignored.</param>
    /// <returns>Ends when the tap was followed, or is kept for after the lock.</returns>
    internal Task Tapped(string? note)
    {
        if (InstallId.Create(note) is not { IsSuccess: true } install)
        {
            return Task.CompletedTask;
        }

        _tap = install.Value;
        return FollowTap();
    }

    /// <summary>Whether the person already looks at what a notification is about.</summary>
    /// <param name="note">The word the notification carries.</param>
    /// <returns>True when that computer's Needs You is on the screen of the open app.</returns>
    internal async Task<bool> Covers(string? note) =>
        OnScreenAndOpen && InstallId.Create(note) is { IsSuccess: true } install && await _screens.Shows(install.Value).ConfigureAwait(true);

    private async Task FollowTap()
    {
        if (!OnScreenAndOpen)
        {
            return;
        }

        // The links that closed while the app was away come first.
        await _left.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (OnScreenAndOpen && _tap is { } install)
        {
            _tap = null;
            await _screens.Tapped(install).ConfigureAwait(true);
        }
    }
}
