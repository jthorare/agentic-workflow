namespace Aw.RemoteLink.Core;

/// <summary>What an edit of the <c>authorized_keys</c> text did.</summary>
public enum AuthorizedKeysOutcome
{
    /// <summary>One line was appended.</summary>
    Added,

    /// <summary>The same key with the same marker was there already: nothing changed.</summary>
    AlreadyPresent,

    /// <summary>The same key was there with another comment, so it has access already: nothing changed.</summary>
    AlreadyAuthorized,

    /// <summary>The phone's line was removed.</summary>
    Removed,

    /// <summary>No line of the phone's had this marker: nothing changed.</summary>
    NothingToRemove,
}
