using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The screens a person opens: the form, the key line, remove, the other install, and what a failure's buttons do.</summary>
internal sealed partial class PhoneScreens
{
    private const int SshPort = 22;

    private void Add() =>
        ShowForm(FormMode.Add, new Computer(ComputerId.Create(_ports.Ids.NewId().ToString("N")).Value, string.Empty, string.Empty, string.Empty, SshPort));

    private void ShowForm(FormMode mode, Computer computer)
    {
        _session.Password.Clear();
        ComputerFormViewModel? form = null;
        form = new ComputerFormViewModel(mode, computer, _session.Password, new FormActions(
            mode == FormMode.Edit ? Keep : SignIn,
            UseKey,
            () => ShowRemove(computer),
            ShowComputers))
        {
            Say = why => SayRefused(form, why),
        };
        Open(form);
    }

    /// <summary>Speaks why a press was refused, when its page is still the open one and the app is in front.</summary>
    /// <param name="page">The page of the press.</param>
    /// <param name="why">The words.</param>
    // why: a removal or an owner check can end after its page was left, or under the lock, and a removal's problem names the computer
    internal void SayRefused(ObservableObject? page, string why)
    {
        if (InFront() && ReferenceEquals(_opened, page))
        {
            Voice.Say(why, urgent: true);
        }
    }

    private async Task Keep(Computer computer)
    {
        var held = _book.Find(computer.Id)?.Computer;
        if (held != computer)
        {
            // The link holds the old address: it is closed, and the next tap makes one for the new. A new name alone leaves it.
            var renamed = held is not null && held with { Name = computer.Name } == computer;
            if (!renamed)
            {
                await _session.Disconnect(computer.Id).ConfigureAwait(true);
            }

            _book.Put(computer);
            if (renamed)
            {
                _session.Renamed(computer);
                _link.Renamed(computer);
            }
        }

        ShowComputers();
    }

    private Task SignIn(Computer computer)
    {
        _book.Put(computer);
        return Start(computer, _session.SignInWithPassword);
    }

    private async Task UseKey(Computer computer)
    {
        _session.Password.Clear();
        _book.Put(computer);
        try
        {
            _book.NoteKeyMayBeThere(computer.Id);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            ShowNotSaved(computer, () => UseKey(computer));
            return;
        }

        IKeySigner signer;
        try
        {
            signer = await _ports.Link.Keys.KeyFor(computer.Id, CancellationToken.None).ConfigureAwait(true);
        }
        catch (CryptographicException refused)
        {
            Open(new FailureViewModel(computer.Name, FailureText.NoKey(refused.Message), _ => UseKey(computer), ShowComputers));
            return;
        }

        var line = AuthorizedKeyLine.Render(signer, computer.Id.Value).Value;
        KeyLineViewModel? page = null;
        page = new KeyLineViewModel(computer, line, _ports.Clipboard, () => Start(computer, _session.Connect), ShowComputers) { Say = why => SayRefused(page, why) };
        Open(page);
    }

    private void ShowRemove(Computer computer)
    {
        // Stands for what this screen removes: a removal that doesn't happen puts back the switch it turned off.
        var removal = new object();
        RemoveComputerViewModel? screen = null;
        screen = new RemoveComputerViewModel(
            computer,
            _book.Find(computer.Id)?.KeyMayBeThere == true,
            alsoKey => Remove(computer, alsoKey, removal),
            () => Kept(computer, removal, Drop(computer, removal)),
            () =>
            {
                // One that ended and left the computer there. One still running does this itself when it ends.
                if (screen?.Problem is not null)
                {
                    Notices.Restore(computer.Id, removal);
                }

                ShowComputers();
                return _session.StopRemoval();
            })
        {
            Say = why => SayRefused(screen, why),
            AddressNote = _book.Find(computer.Id)?.MayHoldAddress == true && _session.StateOf(computer.Id).Phase != LinkPhase.Connected ? PhoneLabels.MayStillHold(computer) : null,
        };
        Open(screen);
    }

    private Task Act(FailureAction action)
    {
        if (_session.Current is not { } computer)
        {
            return Task.CompletedTask;
        }

        return action switch
        {
            FailureAction.TryAgain => TryAgain(computer),
            FailureAction.UseKey => UseKey(computer),
            FailureAction.StartSindri => Start(computer, _session.StartSindri),
            FailureAction.PairAgain => Start(computer, _session.PairAgain),
            FailureAction.CheckAgain => Start(computer, _session.CheckFingerprintAgain),
            FailureAction.CompareFingerprints => Compare(computer),
            FailureAction.DontConnect => Stop(),
            FailureAction.RemoveKey => TakeKeyOff(computer, _session.State.InstallChange?.Now),
            FailureAction.CopyInstallSteps => CopySteps(Screen as FailureViewModel),
            FailureAction.EnterPassword or FailureAction.UseNewInstall or FailureAction.OpenSettings => Show(action, computer),
            _ => Show(action, computer),
        };
    }

    private async Task CopySteps(FailureViewModel? page)
    {
        var copied = await _ports.Clipboard.SetText(PhoneLabels.InstallSteps, CancellationToken.None).ConfigureAwait(true);
        var words = copied ? PhoneLabels.Copied : PhoneLabels.StepsNotCopied;
        page?.Note = words;

        // why: the same words again change nothing on the screen, and the copy can end after the page was left or under the lock
        if (InFront() && ReferenceEquals(Screen, page))
        {
            Voice.Say(words, urgent: !copied);
        }
    }

    private Task Show(FailureAction action, Computer computer)
    {
        if (action == FailureAction.EnterPassword)
        {
            ShowForm(FormMode.Password, computer);
        }
        else if (action == FailureAction.UseNewInstall)
        {
            var (detail, change) = (_session.State.Detail ?? string.Empty, _session.State.InstallChange);
            Open(new NewInstallViewModel(computer.Name, detail, () => UseInstall(computer, change), Back));
        }
        else
        {
            _ports.System.OpenSettings();
        }

        return Task.CompletedTask;
    }

    // A password sign-in that failed before the key got there needs the password again, and it is gone: the form asks for it.
    private Task TryAgain(Computer computer)
    {
        if (_session.StartedWithPassword && _book.Find(computer.Id)?.HasKey != true)
        {
            ShowForm(FormMode.Password, computer);
            return Task.CompletedTask;
        }

        return Start(computer, _session.Connect);
    }

    // After a password sign-in the link has failed and holds no question; connecting with the key asks it again, and sends nothing before the answer.
    private async Task Compare(Computer computer)
    {
        if (_session.State.Phase != LinkPhase.CheckingHostKey)
        {
            _session.Pick(computer);
            await _session.Connect().ConfigureAwait(true);
        }

        _link.Compare();
        Follow();
    }

    private void Back()
    {
        _opened = null;
        Follow();
    }
}
