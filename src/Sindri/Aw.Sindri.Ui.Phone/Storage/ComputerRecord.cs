using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>One saved computer as the phone's file holds it. There is no field for a password, on purpose.</summary>
internal sealed record ComputerRecord(
    string Id,
    string Name,
    string Host,
    string User,
    int Port,
    bool HasKey,
    DateTimeOffset? LastConnected,
    bool KeyMayBeThere = false,
    bool PasswordWentOut = false,
    IReadOnlyList<KeyLeft>? KeysElsewhere = null,
    string? PinnedHost = null,
    string? StartPrompt = null,
    SentStart? StartSent = null,
    bool WantsNotices = false,
    bool MayHoldAddress = false,
    bool AddressConfirmed = false,
    bool LacksAppleKey = false,
    BoardPicks? Boards = null);
