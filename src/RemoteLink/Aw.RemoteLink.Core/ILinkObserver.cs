namespace Aw.RemoteLink.Core;

/// <summary>Told each time a link's state changes, in order. It runs on the thread that changed the state, so it must return fast.</summary>
public interface ILinkObserver
{
    /// <summary>A link changed state.</summary>
    /// <param name="computer">Which computer.</param>
    /// <param name="state">The new state.</param>
    public void Changed(ComputerId computer, LinkState state);
}
