namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>What the phone app keeps between starts. Nothing in it is a secret.</summary>
/// <param name="Computers">The saved computers, in the order they were added.</param>
/// <param name="LockOn">True when the app asks for its owner.</param>
/// <param name="LockAfter">How long the app may be in the background before it locks; zero locks every time.</param>
public sealed record PhoneData(IReadOnlyList<SavedComputer> Computers, bool LockOn, TimeSpan LockAfter)
{
    /// <summary>Gets what a new phone starts with: no computers, the lock on, 5 minutes.</summary>
    public static PhoneData New { get; } = new([], LockOn: true, TimeSpan.FromMinutes(5));

    /// <summary>
    /// Gets the name of the kept file when saved computers couldn't be read and the head put their file aside, else null. It stays until the person has seen it,
    /// because this phone's key may still be on those computers.
    /// </summary>
    public string? SetAside { get; init; }

    /// <summary>Gets which alerts the person wants.</summary>
    public NoticeKinds Notices { get; init; } = NoticeKinds.All;

    /// <summary>Gets a value indicating whether a reply to the Mate may be sent from a notification while the app's lock is on.</summary>
    public bool MateReplies { get; init; }
}
