using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Snapshots;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The saved computers and the lock's settings: what is in the store, and the only writer of it. The link notes what it is about to send on its own threads,
/// so every change is made under one lock.
/// </summary>
internal sealed class PhoneBook(IPhoneStore store)
{
    private readonly Lock _lock = new();
    private PhoneData _data = store.Load();

    /// <summary>Gets what the tabs of the saved computers showed last. It goes with the computer.</summary>
    internal SnapshotCache Snapshots { get; } = new(store.Snapshots);

    /// <summary>Gets or sets who is told that a computer was connected. Called outside the lock, on any thread.</summary>
    internal Action<ComputerId>? Connected { get; set; }

    /// <summary>Gets or sets who drops what this phone kept of a computer's work: it was removed, or it no longer knows this phone or its key. Any thread.</summary>
    internal Action<ComputerId>? AccessGone { get; set; }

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
        lock (_lock)
        {
            if (Find(computer.Id) is not { } known)
            {
                Save(_data with { Computers = [.. _data.Computers, new SavedComputer(computer)] });
            }
            else
            {
                if (!SamePlace(known.Computer, computer))
                {
                    Snapshots.Wipe(computer.Id.Value);   // why: another address may be another computer
                }

                Change(computer.Id, saved => (saved.Computer.User == computer.User ? saved : Moved(saved, new KeyLeft(saved.Computer.User, KeyHost(saved)))) with
                {
                    Computer = computer,
                    PinnedHost = saved.Computer.Host == computer.Host ? saved.PinnedHost : KeyHost(saved),
                });
            }
        }
    }

    /// <summary>This phone's key is about to be written to the computer, or its line is about to be shown: saved before that happens. Any thread.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteKeyMayBeThere(ComputerId id) => Change(id, static saved => saved with { KeyMayBeThere = true });

    /// <summary>A password is about to go to the computer: saved before that happens. Any thread.</summary>
    /// <param name="id">Which computer.</param>
    internal void NotePasswordGoes(ComputerId id) => Change(id, static saved => saved with { PasswordWentOut = true });

    /// <summary>Saves whether the computer takes this phone's key. One that refuses it may still hold the line.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="hasKey">Whether it does.</param>
    internal void NoteKey(ComputerId id, bool hasKey)
    {
        Change(id, saved => saved with { HasKey = hasKey, KeyMayBeThere = saved.KeyMayBeThere || hasKey });
        if (!hasKey)
        {
            NoteAccessEnded(id);
        }
    }

    /// <summary>The computer no longer knows this phone.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteAccessEnded(ComputerId id) => AccessGone?.Invoke(id);

    /// <summary>The person trusts another fingerprint: the saved computer stands for another machine from now on, and the key may stay on the old one.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="fingerprint">The old fingerprint.</param>
    internal void NoteNewMachine(ComputerId id, string? fingerprint) =>
        Change(id, saved => Moved(saved, new KeyLeft(saved.Computer.User, KeyHost(saved), Fingerprint: fingerprint)) with
        {
            PinnedHost = null,
            MayHoldAddress = false,
            AddressConfirmed = false,
            LacksAppleKey = false,
        });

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
    });

    /// <summary>The computer itself said that this phone's key is gone.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteKeyOff(ComputerId id)
    {
        Change(id, static saved => saved with { HasKey = false, KeyMayBeThere = false });
        NoteAccessEnded(id);
    }

    /// <summary>Saves what is typed in the form that starts an agent on a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="text">The text; an empty one forgets it.</param>
    internal void NoteStartPrompt(ComputerId id, string text) => Change(id, saved => saved with { StartPrompt = text.Length == 0 ? null : text });

    /// <summary>Saves a start of an agent that was sent to a computer and is not settled.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="sent">The start, or null when it is settled.</param>
    internal void NoteStartSent(ComputerId id, SentStart? sent) => Change(id, saved => saved with { StartSent = sent });

    /// <summary>Saves which boards of a computer the person opens.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="picks">The boards.</param>
    internal void NoteBoards(ComputerId id, BoardPicks picks) => Change(id, saved => saved with { Boards = picks });

    /// <summary>Saves that the phone is connected to a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="now">The wall clock.</param>
    internal void NoteConnected(ComputerId id, DateTimeOffset now)
    {
        Change(id, saved => saved with { HasKey = true, KeyMayBeThere = true, PasswordWentOut = false, PinnedHost = null, LastConnected = now });
        Connected?.Invoke(id);
    }

    /// <summary>Takes a computer off the list.</summary>
    /// <param name="id">Which computer.</param>
    internal void Remove(ComputerId id)
    {
        lock (_lock)
        {
            Snapshots.Wipe(id.Value);   // first: an app that is killed in between leaves no snapshot without its computer
            Save(_data with { Computers = [.. _data.Computers.Where(c => c.Computer.Id != id)] });
            store.ForgetChats(id.Value);
        }

        NoteAccessEnded(id);
    }

    /// <summary>Saves a computer's notifications switch.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="wanted">Whether it is on.</param>
    internal void NoteWanted(ComputerId id, bool wanted) => Change(id, saved => saved with { WantsNotices = wanted });

    /// <summary>This phone's address is about to go to a computer: saved before that happens.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteAddressGoes(ComputerId id) => Change(id, static saved => saved with { MayHoldAddress = true });

    /// <summary>Saves whether the computer said, at this call, that it has the address.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="confirmed">Whether it did.</param>
    /// <param name="lacksKey">Whether it said that it has no Apple key.</param>
    internal void NoteAddressConfirmed(ComputerId id, bool confirmed, bool lacksKey) =>
        Change(id, saved => saved with { AddressConfirmed = confirmed, LacksAppleKey = lacksKey });

    /// <summary>The computer holds no address of this phone.</summary>
    /// <param name="id">Which computer.</param>
    internal void NoteAddressGone(ComputerId id) =>
        Change(id, static saved => saved with { MayHoldAddress = false, AddressConfirmed = false, LacksAppleKey = false });

    /// <summary>Saves which alerts the person wants.</summary>
    /// <param name="kinds">The alerts.</param>
    internal void NoteKinds(NoticeKinds kinds)
    {
        lock (_lock)
        {
            Save(_data with { Notices = kinds });
        }
    }

    /// <summary>Saves whether a notification may reply to the Mate while the lock is on.</summary>
    /// <param name="on">Whether it may.</param>
    internal void NoteMateReplies(bool on)
    {
        lock (_lock)
        {
            Save(_data with { MateReplies = on });
        }
    }

    /// <summary>The person has seen that saved computers couldn't be read.</summary>
    internal void SeenSetAside()
    {
        lock (_lock)
        {
            Save(_data with { SetAside = null });
        }
    }

    /// <summary>Saves the lock's settings.</summary>
    /// <param name="on">Whether the lock is used.</param>
    /// <param name="after">How long the app may be away.</param>
    internal void SetLock(bool on, TimeSpan after)
    {
        lock (_lock)
        {
            Save(_data with { LockOn = on, LockAfter = after });
        }
    }

    private static bool SamePlace(Computer one, Computer other) => one.Host == other.Host && one.User == other.User && one.Port == other.Port;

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
    private void Change(ComputerId id, Func<SavedComputer, SavedComputer> change)
    {
        lock (_lock)
        {
            if (Find(id) is { } saved && change(saved) is var next && next != saved)
            {
                Save(_data with { Computers = [.. _data.Computers.Select(c => c.Computer.Id == id ? next : c)] });
            }
        }
    }

    private void Save(PhoneData data)
    {
        store.Save(data);
        _data = data;
    }
}
