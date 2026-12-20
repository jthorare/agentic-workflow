using Aw.RemoteLink.Core;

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
        Open(new ComputerFormViewModel(mode, computer, _session.Password, new FormActions(
            mode == FormMode.Edit ? Keep : SignIn,
            UseKey,
            () => ShowRemove(computer),
            ShowComputers)));
    }

    private async Task Keep(Computer computer)
    {
        if (_book.Find(computer.Id)?.Computer != computer)
        {
            // The link holds the old address: it is closed, and the next tap makes one for the new.
            await _session.Disconnect(computer.Id).ConfigureAwait(true);
            _book.Put(computer);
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
        _book.NoteKeyMayBeThere(computer.Id);
        var signer = await _ports.Link.Keys.KeyFor(computer.Id, CancellationToken.None).ConfigureAwait(true);
        var line = AuthorizedKeyLine.Render(signer, computer.Id.Value).Value;
        Open(new KeyLineViewModel(computer, line, _ports.Clipboard, () => Start(computer, _session.Connect), ShowComputers));
    }

    private void ShowRemove(Computer computer) => Open(new RemoveComputerViewModel(
        computer,
        _book.Find(computer.Id)?.KeyMayBeThere == true,
        alsoKey => Remove(computer, alsoKey),
        () =>
        {
            ShowComputers();
            return _session.StopRemoval();
        }));

    private async Task<string?> Remove(Computer computer, bool alsoKey)
    {
        if (alsoKey && await _session.RemoveKey(computer).ConfigureAwait(true) is { } why)
        {
            return PhoneLabels.KeyNotConfirmed(computer, why);
        }

        await _session.Disconnect(computer.Id).ConfigureAwait(true);
        await _ports.Link.Secrets.Remove(computer.Id, CancellationToken.None).ConfigureAwait(true);
        _book.Remove(computer.Id);
        ShowComputers();
        return null;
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
            FailureAction.CompareFingerprints => Compare(computer),
            FailureAction.DontConnect => Stop(),
            FailureAction.RemoveKey => Show(action, computer),
            FailureAction.CopyInstallSteps => _ports.Clipboard.SetText(PhoneLabels.InstallSteps, CancellationToken.None),
            FailureAction.EnterPassword or FailureAction.UseNewInstall or FailureAction.OpenSettings => Show(action, computer),
            _ => Show(action, computer),
        };
    }

    private Task Show(FailureAction action, Computer computer)
    {
        if (action == FailureAction.EnterPassword)
        {
            ShowForm(FormMode.Password, computer);
        }
        else if (action == FailureAction.RemoveKey)
        {
            ShowRemove(computer);
        }
        else if (action == FailureAction.UseNewInstall)
        {
            Open(new NewInstallViewModel(computer.Name, _session.State.Detail ?? string.Empty, () => Start(computer, _session.UseNewInstall), Back));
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
