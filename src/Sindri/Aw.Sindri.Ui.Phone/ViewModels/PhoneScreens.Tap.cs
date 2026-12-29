using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A tap on a notification: the computer it came from, then its Needs You. It never costs the person text they typed, and where it opens nothing it says so.</summary>
internal sealed partial class PhoneScreens
{
    private int _taps;
    private ComputerId? _toNeedsYou;

    /// <summary>Opens Needs You on the computer a notification came from, or says why not.</summary>
    /// <param name="install">The install id the notification carries.</param>
    /// <returns>Ends when the computer is on the screen, or the list says why not.</returns>
    internal async Task Tapped(InstallId install)
    {
        var tap = ++_taps;
        var saved = await ComputerOf(install).ConfigureAwait(true);

        // A later tap wins. A sign-in that runs is left as it is.
        if (tap != _taps || _session.IsSigningInWithPassword || LeftOpen(saved, install))
        {
            return;
        }

        if (saved is null)
        {
            Say(NotHere(install));
            return;
        }

        await Reach(saved, tap).ConfigureAwait(true);
    }

    // A form that is being filled in and a removal stay up, with the line on them.
    private bool LeftOpen(SavedComputer? saved, InstallId install)
    {
        if (_opened is not (ComputerFormViewModel or RemoveComputerViewModel))
        {
            return false;
        }

        var line = saved is null ? NotHere(install) : PhoneLabels.TapOverPage(saved.Computer);
        if (_opened is ComputerFormViewModel form)
        {
            // why: emptied first, so that the card comes anew and scrolls into view again
            form.TapLine = string.Empty;
            form.TapLine = line;
        }
        else if (_opened is RemoveComputerViewModel removal)
        {
            removal.TapLine = string.Empty;
            removal.TapLine = line;
        }

        SayUnlocked(line);
        return true;
    }

    private string NotHere(InstallId install) =>
        _book.Data.Removed.Contains(install.Value, StringComparer.Ordinal) ? PhoneLabels.TapFromRemoved : PhoneLabels.TapFromUnknown;

    /// <summary>Whether the person already looks at what a notification is about, so that it needs no banner.</summary>
    /// <param name="install">The install id the notification carries.</param>
    /// <returns>True when that computer's Needs You is on the screen and its link is up: a page that can't load it covers nothing.</returns>
    internal async Task<bool> Shows(InstallId install) =>
        Screen is HomeViewModel { ShowsNeedsYou: true, IsLive: true } home && await PairedWith(home.Computer.Id).ConfigureAwait(true) == install;

    private async Task Reach(SavedComputer saved, int tap)
    {
        var computer = saved.Computer;

        // A dial after a return or an unlock reads the keychain before the state says so: another one would be refused as busy, and it is followed instead.
        var pending = _session.IsDialPending(computer.Id);
        if (_session.Current?.Id == computer.Id && (pending || _session.State.Phase is not (LinkPhase.Idle or LinkPhase.Failed)))
        {
            // The link is up or on its way: nothing new is dialled.
            FollowDial(computer);
        }
        else if (_link.Tabs is { HoldsText: true } other && other.Computer.Id != computer.Id)
        {
            Say(PhoneLabels.TapWouldLoseText(computer, other.Computer));
        }
        else if (!saved.HasKey)
        {
            Say(PhoneLabels.TapNoKey(computer));
        }
        else if (pending)
        {
            FollowDial(computer);
        }
        else
        {
            await Dial(computer, tap).ConfigureAwait(true);
        }
    }

    private void FollowDial(Computer computer)
    {
        // why: after a new name the link stays and the session holds the old record, which a failure's buttons would save again
        if (_session.Current != computer)
        {
            _session.Pick(computer);
            _link.Restart();   // the same state is drawn again, for this record
        }

        (_toNeedsYou, _opened) = (computer.Id, null);
        Follow();
    }

    private async Task Dial(Computer computer, int tap)
    {
        _toNeedsYou = computer.Id;
        await Start(computer, _session.Connect).ConfigureAwait(true);
        if (tap == _taps && IsOutOfReach(computer))
        {
            await Stop().ConfigureAwait(true);
            Say(PhoneLabels.TapNotReached(computer));
        }
    }

    private bool IsOutOfReach(Computer computer) => _session is { WasConnected: false } && _session.Current?.Id == computer.Id
        && _session.State is { Phase: LinkPhase.Failed, Failure: LinkFailure.Unreachable or LinkFailure.ConnectionRefused or LinkFailure.ConnectionLost };

    // One computer can be saved twice, under its name at home and on a VPN: the entry that is connected wins, then the current one, then the last used.
    private async Task<SavedComputer?> ComputerOf(InstallId install)
    {
        List<SavedComputer> paired = [];
        foreach (var saved in _book.Data.Computers)
        {
            if (await PairedWith(saved.Computer.Id).ConfigureAwait(true) == install)
            {
                paired.Add(saved);
            }
        }

        return paired.OrderByDescending(s => _session.StateOf(s.Computer.Id).Phase is LinkPhase.Connected or LinkPhase.CheckingLink or LinkPhase.Reconnecting)
            .ThenByDescending(s => _session.Current?.Id == s.Computer.Id)
            .ThenByDescending(static s => s.LastConnected)
            .FirstOrDefault();
    }

    // What the phone keeps for each computer holds the install it is paired with. Secrets that can't be read name none.
    private async Task<InstallId?> PairedWith(ComputerId computer)
    {
        try
        {
            return (await _ports.Link.Secrets.Load(computer, CancellationToken.None).ConfigureAwait(true)).Paired?.Install;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private void ShowTapped()
    {
        if (_opened is null && _link.Screen is HomeViewModel home && home.Computer.Id == _toNeedsYou)
        {
            _toNeedsYou = null;
            home.ShowNeedsYou();
        }
    }

    private void Say(string line)
    {
        ShowComputers();
        _computers.TapLine = line;
        SayUnlocked(line);
    }

    // why: the line can end after the app left or locked, and it names a computer
    private void SayUnlocked(string line)
    {
        if (InFront())
        {
            Voice.Say(line, urgent: false);
        }
    }
}
