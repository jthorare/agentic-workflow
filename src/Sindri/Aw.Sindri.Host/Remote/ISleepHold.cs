namespace Aw.Sindri.Host.Remote;

/// <summary>A running request to the system not to sleep when idle. Disposing it lets the computer sleep again.</summary>
internal interface ISleepHold : IDisposable
{
    /// <summary>Whether the request still stands.</summary>
    internal bool Held { get; }
}
