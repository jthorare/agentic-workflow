namespace Aw.RemoteLink.Core;

/// <summary>One open port forward. Dispose never blocks the caller beyond a short limit, even after the link died.</summary>
public interface ISshForward : IAsyncDisposable
{
    /// <summary>Gets the loopback port on the phone that reaches the computer's Sindri.</summary>
    public int LocalPort { get; }
}
