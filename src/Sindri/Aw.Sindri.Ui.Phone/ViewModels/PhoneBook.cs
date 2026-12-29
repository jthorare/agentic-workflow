using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The saved computers and the lock's settings: what is in the store, and the only writer of it. The link notes what it is about to send on its own threads,
/// so writes are made one at a time.
/// </summary>
internal sealed class PhoneBook(IPhoneStore store, LateWrites? writes = null)
{
    private const int RemovedKept = 8;

    private readonly Lock _disk = new();   // held for a write of the file, and always taken before _lock
    private readonly Lock _lock = new();   // held for what is in memory
    private PhoneData _data = store.Load();
    private bool _unsaved;   // a write failed, so the disk is behind what is held here
    private bool _placeUnsaved;   // one of those was a computer's own entry, so the disk may name another place

    /// <summary>Gets the writes that wait, or null when every change is written at once.</summary>
    internal LateWrites? Writes => writes;

    /// <summary>Writes what still waits, and what an earlier write could not put on the disk, before it returns.</summary>
    internal void Flush()
    {
        writes?.Flush();

        // why: a write that failed no longer waits, so it is made here
        CatchUp();
    }

    /// <summary>Gets what is kept.</summary>
    internal PhoneData Data
    {
        get
        {
            lock (_lock)
            {
                return _data;
            }
        }
    }

    /// <summary>Finds a saved computer.</summary>
    /// <param name="id">Its id.</param>
    /// <returns>It, or null.</returns>
    internal SavedComputer? Find(ComputerId id) => Data.Computers.FirstOrDefault(c => c.Computer.Id == id);

    /// <summary>
    /// Saves a computer under its id, new or edited. With another host it is usually the same computer, and the trusted fingerprint says so when it isn't.
    /// With another login name the key is in another account: that place is remembered.
    /// </summary>
    /// <param name="computer">What the person typed.</param>
    internal void Put(Computer computer)
    {
        using var disk = _disk.EnterScope();
        using var held = _lock.EnterScope();
        if (Find(computer.Id) is null)
        {
            Save(_data with { Computers = [.. _data.Computers, new SavedComputer(computer)] });
        }
        else
        {
            Change(computer.Id, saved => (saved.Computer.User == computer.User ? saved : Moved(saved, new KeyLeft(saved.Computer.User, KeyHost(saved)))) with
            {
                Computer = computer,
                PinnedHost = saved.Computer.Host == computer.Host ? saved.PinnedHost : KeyHost(saved),
            });
        }

        _placeUnsaved = _unsaved;
    }

    /// <summary>This phone's key is about to be written to the computer, or its line is about to be shown: saved before that happens. Any thread.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteKeyMayBeThere(ComputerId id) => Change(id, static saved => saved with { KeyMayBeThere = true }, mustHold: true);

    /// <summary>A password is about to go to the computer: saved before that happens. Any thread.</summary>
    /// <param name="id">Which computer.</param>
    internal void NotePasswordGoes(ComputerId id) => Change(id, static saved => saved with { PasswordWentOut = true });

    /// <summary>Saves whether the computer takes this phone's key. One that refuses it may still hold the line.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="hasKey">Whether it does.</param>
    internal void NoteKey(ComputerId id, bool hasKey) => Change(id, saved => saved with { HasKey = hasKey, KeyMayBeThere = saved.KeyMayBeThere || hasKey });

    /// <summary>The person trusts another fingerprint: the saved computer stands for another machine from now on, and the key may stay on the old one.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="fingerprint">The old fingerprint.</param>
    internal void NoteNewMachine(ComputerId id, string? fingerprint) =>
        Change(id, saved => Moved(saved, new KeyLeft(saved.Computer.User, KeyHost(saved), Fingerprint: fingerprint)) with { PinnedHost = null, MayHoldAddress = false, AddressConfirmed = false, LacksAppleKey = false }, mustHold: true);

    /// <summary>Removes what the card reply boxes of a computer keep.</summary>
    /// <param name="id">The computer.</param>
    internal void ForgetCards(ComputerId id) => store.ForgetCards(id.Value);

    /// <summary>Another install answered and took this phone's key.</summary>
    /// <param name="id">Which computer it answered for.</param>
    /// <param name="install">That install.</param>
    internal void NoteKeyOnInstall(ComputerId id, InstallId install) => Change(id, saved => With(saved, OnInstall(saved, install)));

    /// <summary>That install said that this phone's key is gone.</summary>
    /// <param name="id">Which computer it answered for.</param>
    /// <param name="install">That install.</param>
    internal void NoteKeyOffInstall(ComputerId id, InstallId install) => Change(id, saved => Without(saved, OnInstall(saved, install)));

    /// <summary>The person takes the install that answers instead of the one this phone knew: the key may stay on that one.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="change">Both installs.</param>
    internal void NoteNewInstall(ComputerId id, InstallChange change) => Change(id, saved =>
    {
        var next = change.Was is { } was ? With(saved, OnInstall(saved, was)) : saved;
        next = change.Now is { } now ? Without(next, OnInstall(saved, now)) : next;
        return next with { MayHoldAddress = false, AddressConfirmed = false, LacksAppleKey = false };
    }, mustHold: true);

    /// <summary>The computer itself said that this phone's key is gone.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteKeyOff(ComputerId id) => Change(id, static saved => saved with { HasKey = false, KeyMayBeThere = false });

    /// <summary>Saves what is typed in the form that starts an agent on a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="text">The text; an empty one forgets it.</param>
    internal void NoteStartPrompt(ComputerId id, string text)
    {
        var prompt = text.Length == 0 ? null : text;

        // why: a cleared prompt is written at once, or an app that ends now would offer a started text again
        if (writes is null || prompt is null)
        {
            Change(id, saved => saved with { StartPrompt = prompt });
            return;
        }

        lock (_lock)
        {
            if (Find(id) is { } saved && (_unsaved || !string.Equals(saved.StartPrompt, prompt, StringComparison.Ordinal)))
            {
                (_data, _unsaved) = (Holding(id, saved with { StartPrompt = prompt }), true);
                writes.Later("computers", CatchUp);
            }
        }
    }

    /// <summary>Saves a start of an agent that was sent to a computer and is not settled.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="sent">The start, or null when it is settled.</param>
    // why: a start goes out only when it is on the disk, or an app that iOS ends could send it a second time under a new key. So this one write may fail.
    internal void NoteStartSent(ComputerId id, SentStart? sent) => Change(id, saved => saved with { StartSent = sent }, mustHold: sent is not null);

    /// <summary>Saves that the phone is connected to a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="now">The wall clock.</param>
    internal void NoteConnected(ComputerId id, DateTimeOffset now) =>
        Change(id, saved => saved with { HasKey = true, KeyMayBeThere = true, PasswordWentOut = false, PinnedHost = null, LastConnected = now });

    /// <summary>Takes a computer off the list.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="install">The install it was paired with, kept so that a late notification of it can be named; null when unknown.</param>
    internal void Remove(ComputerId id, InstallId? install = null)
    {
        // why: a chat written after its folder went would bring the folder back. Before the lock: a waiting write takes it
        writes?.Flush();
        using var disk = _disk.EnterScope();
        using var held = _lock.EnterScope();
        // The last few installs that were removed: a notification of theirs can still arrive, and the phone says whose it is not.
        IReadOnlyList<string> removed = install is { } gone ? [.. _data.Removed.Where(r => !string.Equals(r, gone.Value, StringComparison.Ordinal)).TakeLast(RemovedKept - 1), gone.Value] : _data.Removed;
        Save(_data with { Computers = [.. _data.Computers.Where(c => c.Computer.Id != id)], Removed = removed });
        store.ForgetChats(id.Value);
    }

    /// <summary>Saves a computer's notifications switch.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="wanted">Whether it is on.</param>
    internal void NoteWanted(ComputerId id, bool wanted) => Change(id, saved => saved with { WantsNotices = wanted });

    /// <summary>This phone's address is about to go to a computer: saved before that happens.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteAddressGoes(ComputerId id) => Change(id, static saved => saved with { MayHoldAddress = true }, mustHold: true);

    /// <summary>Saves whether the computer said, at this call, that it has the address.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="confirmed">Whether it did.</param>
    /// <param name="lacksKey">Whether it said that it has no Apple key.</param>
    internal void NoteAddressConfirmed(ComputerId id, bool confirmed, bool lacksKey) => Change(id, saved => saved with { AddressConfirmed = confirmed, LacksAppleKey = lacksKey });

    /// <summary>The computer holds no address of this phone.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteAddressGone(ComputerId id) => Change(id, static saved => saved with { MayHoldAddress = false, AddressConfirmed = false, LacksAppleKey = false });

    /// <summary>The person has seen that saved computers couldn't be read.</summary>
    internal void SeenSetAside()
    {
        using var disk = _disk.EnterScope();
        using var held = _lock.EnterScope();
        Save(_data with { SetAside = null });
    }

    /// <summary>Saves the lock's settings.</summary>
    /// <param name="on">Whether the lock is used.</param>
    /// <param name="after">How long the app may be away.</param>
    internal void SetLock(bool on, TimeSpan after)
    {
        using var disk = _disk.EnterScope();
        using var held = _lock.EnterScope();
        Save(_data with { LockOn = on, LockAfter = after }, mustHold: true);
    }

    private static string KeyHost(SavedComputer saved) => saved.PinnedHost ?? saved.Computer.Host;

    private static KeyLeft OnInstall(SavedComputer saved, InstallId install) => new(saved.Computer.User, saved.Computer.Host, install.Value);

    private static SavedComputer With(SavedComputer saved, KeyLeft place) =>
        saved.KeysElsewhere.Contains(place) ? saved : saved with { KeysElsewhere = [.. saved.KeysElsewhere, place] };

    private static SavedComputer Without(SavedComputer saved, KeyLeft place) =>
        saved.KeysElsewhere.Contains(place) ? saved with { KeysElsewhere = [.. saved.KeysElsewhere.Where(k => k != place)] } : saved;

    // The entry stands for another place from now on. Nothing is known about the key there yet.
    private static SavedComputer Moved(SavedComputer saved, KeyLeft old) =>
        saved.KeyMayBeThere ? With(saved, old) with { HasKey = false, KeyMayBeThere = false } : saved;

    // A computer that isn't saved stays unsaved, and a change that changes nothing writes nothing.
    private void Change(ComputerId id, Func<SavedComputer, SavedComputer> change, bool mustHold = false)
    {
        using var disk = _disk.EnterScope();
        using var held = _lock.EnterScope();
        if (Find(id) is { } saved && change(saved) is var next && (next != saved || _unsaved))
        {
            // why: a mark that already holds was on the disk when it was set, so a write that only catches the disk up may fail. Not after an edit
            // that never reached it: the mark there stands for the old place
            Save(Holding(id, next), mustHold && (next != saved || _placeUnsaved));
        }
    }

    private PhoneData Holding(ComputerId id, SavedComputer next) => _data with { Computers = [.. _data.Computers.Select(c => c.Computer.Id == id ? next : c)] };

    // writes the file only when it lacks something; any write since the last change has taken it along
    private void CatchUp()
    {
        using var disk = _disk.EnterScope();
        PhoneData data;
        lock (_lock)
        {
            if (!_unsaved)
            {
                return;
            }

            data = _data;
        }

        // why: outside _lock, so that a key doesn't wait for the disk. _disk keeps this write in order with every other one
        try
        {
            store.Save(data);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return;   // _unsaved stays, so the next change or Flush tries again
        }

        lock (_lock)
        {
            _unsaved = !ReferenceEquals(_data, data);   // a key may have been pressed meanwhile
            _placeUnsaved = false;   // an edit waits for _disk, so this write had the last one
        }
    }

    // why: most callers are a tap or the link's own word on the UI thread, where a throw ends the app. On a full disk the change holds in memory, and the next
    // write that works takes all of it along. What must be on the disk before something goes out, or before the person is told it holds, is thrown instead.
    private void Save(PhoneData data, bool mustHold = false)
    {
        try
        {
            store.Save(data);
            (_unsaved, _placeUnsaved) = (false, false);
        }
        catch (Exception failed) when (!mustHold && failed is IOException or UnauthorizedAccessException)
        {
            _unsaved = true;   // why: see above
        }

        _data = data;
    }
}
