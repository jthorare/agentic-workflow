using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The saved computers and the lock's settings: what is in the store, and the only writer of it.</summary>
internal sealed class PhoneBook(IPhoneStore store)
{
    /// <summary>Gets what is kept.</summary>
    internal PhoneData Data { get; private set; } = store.Load();

    /// <summary>Finds a saved computer.</summary>
    /// <param name="id">Its id.</param>
    /// <returns>It, or null.</returns>
    internal SavedComputer? Find(ComputerId id) => Data.Computers.FirstOrDefault(c => c.Computer.Id == id);

    /// <summary>Saves a computer under its id, new or edited. What is known about its key stays: an edit usually names the same computer another way.</summary>
    /// <param name="computer">What the person typed.</param>
    internal void Put(Computer computer) => Keep(Find(computer.Id) is { } saved ? saved with { Computer = computer } : new SavedComputer(computer));

    /// <summary>Saves whether the computer takes this phone's key.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="hasKey">Whether it does.</param>
    internal void NoteKey(ComputerId id, bool hasKey)
    {
        if (Find(id) is { } saved && saved.HasKey != hasKey)
        {
            Keep(saved with { HasKey = hasKey });
        }
    }

    /// <summary>Saves that the phone is connected to a computer.</summary>
    /// <param name="id">Which computer.</param>
    /// <param name="now">The wall clock.</param>
    internal void NoteConnected(ComputerId id, DateTimeOffset now)
    {
        if (Find(id) is { } saved)
        {
            Keep(saved with { HasKey = true, LastConnected = now });
        }
    }

    /// <summary>Takes a computer off the list.</summary>
    /// <param name="id">Which computer.</param>
    internal void Remove(ComputerId id) => Save(Data with { Computers = [.. Data.Computers.Where(c => c.Computer.Id != id)] });

    /// <summary>Saves the lock's settings.</summary>
    /// <param name="on">Whether the lock is used.</param>
    /// <param name="after">How long the app may be away.</param>
    internal void SetLock(bool on, TimeSpan after) => Save(Data with { LockOn = on, LockAfter = after });

    private void Keep(SavedComputer saved) => Save(Data with
    {
        Computers = Find(saved.Computer.Id) is null
            ? [.. Data.Computers, saved]
            : [.. Data.Computers.Select(c => c.Computer.Id == saved.Computer.Id ? saved : c)],
    });

    private void Save(PhoneData data)
    {
        Data = data;
        store.Save(data);
    }
}
