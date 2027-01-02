using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>One computer in the phone's list. It holds nothing secret: the key, the pin and the credential live behind the link's own ports.</summary>
/// <param name="Computer">What the person typed.</param>
/// <param name="HasKey">True once the computer accepted this phone's key.</param>
/// <param name="LastConnected">When the phone was last connected to it, or null.</param>
public sealed record SavedComputer(Computer Computer, bool HasKey = false, DateTimeOffset? LastConnected = null)
{
    /// <summary>
    /// Gets a value indicating whether this phone's key may be on the computer. Saved before the key is written or its line is shown, and kept until the
    /// computer says that the line is gone.
    /// </summary>
    public bool KeyMayBeThere { get; init; } = HasKey;

    /// <summary>
    /// Gets the host name the trusted fingerprint was last seen at, or null when it is the typed one. An edit changes <see cref="Computer"/> at once; the
    /// fingerprint and the key stay where they were until the person trusts another fingerprint or the phone connects.
    /// </summary>
    public string? PinnedHost { get; init; }

    /// <summary>Gets the other places where this phone's key may be. One leaves the list when that computer says that the key is gone, or with the computer itself.</summary>
    public IReadOnlyList<KeyLeft> KeysElsewhere { get; init; } = [];

    /// <summary>Gets a value indicating whether a password went to the computer that answers here, and it hasn't proven since that it is the right one.</summary>
    public bool PasswordWentOut { get; init; }

    /// <summary>Gets what is typed in the form that starts an agent there and not yet sent, or null.</summary>
    public string? StartPrompt { get; init; }

    /// <summary>Gets the start of an agent sent there and not settled, or null.</summary>
    internal SentStart? StartSent { get; init; }

    /// <summary>Gets a value indicating whether the person turned this computer's notifications on. A new one is off.</summary>
    public bool WantsNotices { get; init; }

    /// <summary>Gets a value indicating whether the computer may hold this phone's address for notifications. The address itself is never saved.</summary>
    public bool MayHoldAddress { get; init; }

    /// <summary>Gets a value indicating whether the computer said, at the last call, that it has the address.</summary>
    public bool AddressConfirmed { get; init; }

    /// <summary>Gets a value indicating whether the computer said, with its yes to the address, that it has no Apple key to send with.</summary>
    public bool LacksAppleKey { get; init; }

    /// <summary>Gets the boards that were opened last there and the starred ones.</summary>
    public BoardPicks Boards { get; init; } = BoardPicks.None;
}
