namespace Aw.RemoteLink.Core;

/// <summary>What ended one wait of the keeper.</summary>
internal enum Woke
{
    /// <summary>The probe timer ran out.</summary>
    Tick,

    /// <summary>The session reported that the link died.</summary>
    Dropped,

    /// <summary>The app asked for a probe now.</summary>
    Kicked,
}
