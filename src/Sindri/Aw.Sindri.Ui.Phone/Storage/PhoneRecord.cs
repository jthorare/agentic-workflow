namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>The phone's file: the computers and the lock's settings.</summary>
internal sealed record PhoneRecord(IReadOnlyList<ComputerRecord> Computers, bool LockOn, int LockAfterSeconds);
