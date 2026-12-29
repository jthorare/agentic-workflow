using System.Security.Cryptography;
using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Where this phone's key is, and taking it off. A saved computer leaves the list only when no place is left that may have the key, or the person was told.</summary>
internal sealed partial class PhoneScreens
{
    private async Task<string?> Remove(Computer computer, bool alsoKey, object removal)
    {
        // First, while the link that can tell it is still up: taking the key off closes it.
        var (stopped, forgotten) = await ForgetAddress(computer, removal).ConfigureAwait(true);
        if (!stopped && !forgotten)
        {
            return PhoneLabels.AddressNotRemoved(computer);
        }

        return await Kept(computer, removal, stopped ? Task.FromResult<string?>(KeyRemovalText.Stopped) : TakeOff(computer, alsoKey, removal)).ConfigureAwait(true);
    }

    // A computer that stays in the list has its switch as the person left it.
    private async Task<string?> Kept(Computer computer, object removal, Task<string?> removing)
    {
        var why = await removing.ConfigureAwait(true);
        if (why is not null)
        {
            Notices.Restore(computer.Id, removal);
        }

        return why;
    }

    // Stopped when the person went back, or the app locked, while the computer was being told.
    private async Task<(bool Stopped, bool Forgotten)> ForgetAddress(Computer computer, object removal)
    {
        var held = _session.BeginRemoval(computer);
        try
        {
            var forgotten = await Notices.Forget(computer.Id, removal).ConfigureAwait(true);
            return (held.Stopped, forgotten);
        }
        finally
        {
            _session.EndRemoval(held);
        }
    }

    private async Task<string?> TakeOff(Computer computer, bool alsoKey, object removal)
    {
        if (alsoKey && await _session.RemoveKey(computer).ConfigureAwait(true) is { } why)
        {
            return PhoneLabels.KeyNotConfirmed(computer, why);
        }

        var places = _book.Find(computer.Id)?.KeysElsewhere ?? [];
        if (places.Count == 0)
        {
            return await Drop(computer, removal).ConfigureAwait(true);
        }

        // Two installs can answer under one name and one fingerprint, so then nobody knows which of them took the key off.
        if (alsoKey && places.All(static p => p.Install is null))
        {
            _book.NoteKeyOff(computer.Id);
        }

        return PhoneLabels.KeysElsewhere(computer, places);
    }

    private async Task<string?> Drop(Computer computer, object removal)
    {
        // "From this phone only" goes on whatever the computer answered.
        if ((await ForgetAddress(computer, removal).ConfigureAwait(true)).Stopped)
        {
            return KeyRemovalText.Stopped;
        }

        await _session.Disconnect(computer.Id).ConfigureAwait(true);
        var install = await PairedWith(computer.Id).ConfigureAwait(true);   // read before it goes
        try
        {
            await _ports.Link.Secrets.Remove(computer.Id, CancellationToken.None).ConfigureAwait(true);
        }
        catch (CryptographicException refused)
        {
            return PhoneLabels.NotForgotten(computer, refused.Message);
        }

        _link.Drop(computer.Id);
        _book.Remove(computer.Id, install);
        Notices.Gone(computer.Id);

        // A removal that ends late, after the person went on to another computer, leaves them where they are.
        if ((_opened is RemoveComputerViewModel shown && string.Equals(shown.Name, computer.Name, StringComparison.Ordinal)) || _session.Current?.Id == computer.Id)
        {
            ShowComputers();
        }
        else
        {
            Fill();
            Listener?.Invoke();
        }

        return null;
    }

    // Takes the key off the computer that answers under a saved one's name. The saved one stays: it is another install, and its own key may still be there.
    private async Task TakeKeyOff(Computer computer, InstallId? install)
    {
        var working = new FailureViewModel(computer.Name, KeyRemovalText.Working(computer), _ => _session.StopRemoval(), ShowComputers);
        Open(working);
        var why = await _session.RemoveKey(computer).ConfigureAwait(true);
        if (why is null && install is { } cleaned)
        {
            _book.NoteKeyOffInstall(computer.Id, cleaned);
        }

        if (ReferenceEquals(_opened, working))
        {
            var card = why is null ? KeyRemovalText.OffOther(computer) : KeyRemovalText.MaybeOnOther(computer, why);
            Open(new FailureViewModel(computer.Name, card, action => action == FailureAction.RemoveKey ? TakeKeyOff(computer, install) : Stop(), ShowComputers));
        }
    }

    private Task UseInstall(Computer computer, InstallChange? change)
    {
        try
        {
            if (change is not null)
            {
                _book.NoteNewInstall(computer.Id, change);
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            ShowNotSaved(computer, () => TryAgain(computer));
            return Task.CompletedTask;
        }

        ForgetCards(computer);

        return Start(computer, _session.UseNewInstall);
    }

    // why: a send kept for the Sindri that was there would reach an agent of the new one with one tap. The tabs go first, so none writes it back
    private void ForgetCards(Computer computer)
    {
        _link.Drop(computer.Id);
        _book.ForgetCards(computer.Id);
    }

    private Task Trust()
    {
        if (_session is { Current: { } computer, State.HostKey: { IsChanged: true } key })
        {
            try
            {
                _book.NoteNewMachine(computer.Id, key.OldSha256);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                ShowNotSaved(computer, () => TryAgain(computer));
                return Task.CompletedTask;
            }

            ForgetCards(computer);
        }

        return Go(_session.Trust);
    }

    private void ShowNotSaved(Computer computer, Func<Task> again) =>
        Open(new FailureViewModel(computer.Name, FailureText.NotSaved(), _ => again(), ShowComputers));
}
