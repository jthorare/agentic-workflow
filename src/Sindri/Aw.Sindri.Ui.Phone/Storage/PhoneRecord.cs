using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The phone's file: the computers and the lock's settings.</summary>
internal sealed record PhoneRecord(IReadOnlyList<ComputerRecord> Computers, bool LockOn, int LockAfterSeconds, string? SetAside = null, int Version = 1,
    NoticeKinds? Notices = null, bool MateReplies = false);
