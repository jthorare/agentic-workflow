namespace Aw.Sindri.Ui.Phone.Snapshots;

/// <summary>What one tab showed of one computer, as a file holds it.</summary>
internal interface ISnapshot
{
    /// <summary>Gets when it was read from the computer.</summary>
    public DateTimeOffset At { get; }
}
