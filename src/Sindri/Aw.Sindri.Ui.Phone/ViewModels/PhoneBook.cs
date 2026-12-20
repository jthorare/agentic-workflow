using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// The saved computers and the lock's settings: what is in the store, and the only writer of it. The link notes what it is about to send on its own threads,
/// so every change is made under one lock.
/// </summary>
internal sealed class PhoneBook(IPhoneStore store)
{
    private readonly Lock _lock = new();
    private PhoneData _data = store.Load();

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

    /// <summary>Saves a computer under its id, new or edited. What is known about its key stays: an edit usually names the same computer another way.</summary>
    /// <param name="computer">What the person typed.</param>
    internal void Put(Computer computer)
    {
        lock (_lock)
        {
            if (Find(computer.Id) is null)
            {
                Save(_data with { Computers = [.. _data.Computers, new SavedComputer(computer)] });
            }
            else
            {
                Change(computer.Id, saved => saved with { Computer = computer });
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
    internal void NoteKey(ComputerId id, bool hasKey) => Change(id, saved => saved with { HasKey = hasKey, KeyMayBeThere = saved.KeyMayBeThere || hasKey });

    /// <summary>Saves that the phone is connected to a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="now">The wall clock.</param>
    internal void NoteConnected(ComputerId id, DateTimeOffset now) =>
        Change(id, saved => saved with { HasKey = true, KeyMayBeThere = true, PasswordWentOut = false, LastConnected = now });

    /// <summary>Takes a computer off the list.</summary>
    /// <param name="id">Which computer.</param>
    internal void Remove(ComputerId id)
    {
        lock (_lock)
        {
            Save(_data with { Computers = [.. _data.Computers.Where(c => c.Computer.Id != id)] });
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
