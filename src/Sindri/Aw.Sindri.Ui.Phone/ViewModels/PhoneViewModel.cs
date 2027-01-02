using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The phone app: which screen shows. The screens follow the link; the person's taps only start calls and pick where to be. The lock stands before all of them.</summary>
internal sealed partial class PhoneViewModel : ObservableObject
{
    private readonly PhonePorts _ports;
    private readonly KeptSecrets _secrets;
    private readonly PhoneBook _book;
    private readonly PhoneScreens _screens;
    private readonly LockGate _gate = new();
    private readonly LockViewModel _lock;
    private readonly LockViewModel _cover;
    private IntentTarget? _pendingIntent;
    private Task _left = Task.CompletedTask;
    private bool _launched;

    /// <summary>The app over the head's ports. Build it on the UI thread. It starts locked when the lock is on.</summary>
    /// <param name="ports">The ports.</param>
    /// <param name="tabs">The tabs of a connected computer.</param>
    /// <param name="book">The book that Siri or a notification already opened, or null.</param>
    internal PhoneViewModel(PhonePorts ports, IReadOnlyList<PhoneTabKind> tabs, PhoneBook? book = null)
    {
        // why: every screen gets its clock from these ports, and a time of day is written as this phone writes it
        // why: the link writes through the same store that the calls read, so what is kept can't outlive a new pairing
        _secrets = KeptSecrets.Over(ports.Link.Secrets);
        ports = ports with { Clock = new PhoneClock(ports.Clock, ports.System), Link = ports.Link with { Secrets = _secrets } };
        (_ports, _book, Session) = (ports, book ?? new PhoneBook(ports.Store), new LinkSession(ports));
        _secrets.Renewed = id => _book.Snapshots.Wipe(id.Value);
        _book.Snapshots.KeepOnly(_book.Data.Computers.Select(static c => c.Computer.Id.Value));
        _lock = new LockViewModel(ports.Lock.Name, asks: true, Unlock);
        _cover = new LockViewModel(ports.Lock.Name, asks: false, Unlock);
        Voice = new PhoneVoice(ports.System.Announce, ports.Clock);
        _screens = new PhoneScreens(ports, _book, Session, OpenLock, tabs) { Listener = Changed };
        ports.System.NetworkChanged += (_, _) =>
        {
            Session.NetworkChanged();
            _screens.NetworkChanged();
        };
        if (LockOn)
        {
            _gate.Lock();
            _secrets.Open(open: false);
        }
    }

    /// <summary>
    /// Gets the screen that shows; while the app is locked or away it is the lock and nothing else. It raises no change: the view follows
    /// <see cref="Page"/> and <see cref="Cover"/>.
    /// </summary>
    public ObservableObject Screen => Cover ?? Page;

    /// <summary>
    /// Gets the screen the view keeps built. An app that is away and not locked keeps its own, under the <see cref="Cover"/>, so that a person
    /// finds their place again; a locked one has the lock here and nothing else.
    /// </summary>
    public ObservableObject Page => _gate.IsLocked ? _lock : _screens.Screen;

    /// <summary>Gets what lies over the <see cref="Page"/> while the app is away, or null. The phone's app switcher shows it.</summary>
    public ObservableObject? Cover => _gate.IsAway ? _cover : null;

    /// <summary>Gets what speaks to a person who uses VoiceOver: one for the app, so that nothing is said twice.</summary>
    internal PhoneVoice Voice { get; }

    /// <summary>Gets what keeps the computers in step with the notifications switch.</summary>
    internal NoticeSender Notices => _screens.Notices;

    /// <summary>Gets the link the screens follow.</summary>
    internal LinkSession Session { get; }

    // A phone without a passcode can't ask anyone, so the lock doesn't hold there.
    private bool LockOn => _book.Data.LockOn && _ports.Lock.IsAvailable;

    // Asked again after a wait: the app may have left, or locked, in the meantime.
    private bool OnScreenAndOpen => !_gate.IsAway && !_gate.IsLocked;

    /// <summary>
    /// The app is in front of a person. The first time that it is open there, it brings up the computer that was connected last, unless something else was asked
    /// for. Saying it again does nothing.
    /// </summary>
    internal void Launched()
    {
        if (_launched || !OnScreenAndOpen)
        {
            return;
        }

        _launched = true;
        if (_pendingIntent is null && _pending is null)
        {
            new PhoneCommand(_screens.OpenLast).Execute(parameter: null);
        }
    }

    /// <summary>The app left the screen.</summary>
    /// <returns>Ends when nothing secret is held any more.</returns>
    internal Task Leave()
    {
        _gate.Leave(_ports.Clock.GetUtcNow());
        _secrets.Open(open: false);
        Changed();
        Session.Suspend();
        var left = Both(_book.Snapshots.Flush(), _screens.Leave());
        _left = Both(_left, left);   // a close that still runs is waited for too
        return left;
    }

    /// <summary>The app is back on the screen.</summary>
    /// <returns>Ends when the link was told, and closed if the app locked.</returns>
    internal async Task Return()
    {
        var was = _gate.IsLocked;
        var locked = _gate.Return(_ports.Clock.GetUtcNow(), LockOn, _book.Data.LockAfter);
        if (locked)
        {
            _lock.Call(_ports.Lock.Name);
            if (!was)
            {
                // why: an app that starts locked never locked itself: what it kept is shown only after the unlock, and a start without it would have nothing to draw
                _book.Snapshots.WipeAll();
            }
        }

        _secrets.Open(!locked);
        Changed();
        if (!locked)
        {
            _screens.Returned();
        }
        if (locked)
        {
            _left = Close(_left);   // set before any wait, so that an unlock waits for this close
            await _left.ConfigureAwait(true);
            return;
        }

        await _left.ConfigureAwait(true);
        if (OnScreenAndOpen)
        {
            Session.Resume();
            ResumeIntent();
            await ResumeNavigation().ConfigureAwait(true);
        }
    }

    // why: what failed before was thrown to whoever waited for it then; kept, it would fail every later return and unlock
    private static async Task Both(Task before, Task next)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await next.ConfigureAwait(false);
    }

    private async Task Close(Task before)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        await Session.StopAll().ConfigureAwait(true);
        _screens.Locked();
    }

    private async Task Unlock(UnlockMethod method)
    {
        var turn = _gate.Turn;
        var passed = await _ports.Lock.Unlock(method, PhoneLabels.OpenSindri, CancellationToken.None).ConfigureAwait(true);
        if (_gate.Answer(passed, turn))
        {
            // The links close while the question is up; they come back only after that ended.
            await _left.ConfigureAwait(true);
            if (OnScreenAndOpen)
            {
                _secrets.Open(open: true);
                Changed();
                _screens.Returned();
                Session.Resume();
                Launched();
                ResumeIntent();
                await ResumeNavigation().ConfigureAwait(true);
            }
        }
    }

    internal void OpenIntent(IntentTarget target)
    {
        _pendingIntent = target;
        ResumeIntent();
    }

    private void ResumeIntent()
    {
        if (OnScreenAndOpen && _pendingIntent is { } target)
        {
            _pendingIntent = null;
            new PhoneCommand(() => Navigate(target)).Execute(parameter: null);
        }
    }

    private async Task Navigate(IntentTarget target)
    {
        var turn = _gate.Turn;
        if (target.ForegroundReason == "start_agent" || target.TargetTab == "needs_you" || target.TargetId is not null)
        {
            if (!await _ports.Lock.Unlock(UnlockMethod.Biometrics, PhoneLabels.OpenSindri, CancellationToken.None).ConfigureAwait(true))
            {
                return;
            }
        }

        if (turn == _gate.Turn && OnScreenAndOpen)
        {
            await _screens.OpenIntent(target, () => turn == _gate.Turn && OnScreenAndOpen).ConfigureAwait(true);
        }
    }

    private void OpenLock() => _screens.Open(new LockSettingsViewModel(LockOn, _book.Data.LockAfter, ChangeLockAndSay, _screens.ShowComputers)
    {
        Shortcuts = new PhoneCommand(() => _screens.Open(new SiriShortcutsViewModel(_ports.Clipboard, OpenLock))),
    });

    // why: a press that is refused again shows the same words, and its mark alone would leave the second press silent
    private async Task<string?> ChangeLockAndSay(bool on, TimeSpan after)
    {
        var why = await ChangeLock(on, after).ConfigureAwait(true);
        if (why is not null)
        {
            Voice.Say(why, urgent: true);
        }

        return why;
    }

    private async Task<string?> ChangeLock(bool on, TimeSpan after)
    {
        if (on && !_ports.Lock.IsAvailable)
        {
            return PhoneLabels.LockUnavailable;
        }

        if (LockOn && (!on || after > _book.Data.LockAfter))
        {
            var turn = _gate.Turn;
            if (!await _ports.Lock.Unlock(UnlockMethod.Biometrics, PhoneLabels.ChangeLock, CancellationToken.None).ConfigureAwait(true) || turn != _gate.Turn)
            {
                return PhoneLabels.LockUnchanged;
            }
        }

        _book.SetLock(on, after);
        _ports.Notices.Offer(NoticeCategories.For(_book.Data));
        return null;
    }

    // why: while the app is away the page isn't told of a new screen, so nothing is built or starts under the cover (a form would ask for its
    // keyboard where it can't have one). Both changes happen in this one call, so no frame falls between them.
    private void Changed()
    {
        if (!_gate.IsAway)
        {
            OnChanged(nameof(Page));
        }

        OnChanged(nameof(Cover));
        if (NavigationNotice is not null)
        {
            OnChanged(nameof(ShowsNotice));
        }

        ResumeWaiting();
        TryNavigate();
    }
}
