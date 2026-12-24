namespace Aw.RemoteLink.Core;

/// <summary>What the pinned key says about the key a computer showed.</summary>
public enum HostKeyVerdict
{
    /// <summary>No key is pinned: ask the person.</summary>
    Ask,

    /// <summary>The key is the pinned one: go on.</summary>
    Same,

    /// <summary>The key differs from the pinned one: stop.</summary>
    Changed,
}
