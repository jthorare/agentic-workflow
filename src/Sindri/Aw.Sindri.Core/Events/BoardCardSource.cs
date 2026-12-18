namespace Aw.Sindri.Core.Events;

/// <summary>
/// What a card stands for (issue 5247): the identity its id is derived from, so every delivery about the same work lands on the same card. A Linear issue is named by its
/// immutable id, never by its key ('AW-12' changes when the issue moves teams). Work with no ticket gets a local id minted once from the caller's key.
/// </summary>
/// <param name="Kind">'linear' or 'local' (<see cref="Linear"/>, <see cref="Local"/>).</param>
/// <param name="Identity">The Linear issue's uuid, in lower case; or the local id, 'loc_' and 32 hex digits (named Identity because a raw string id may not sit in a public signature, AW1001).</param>
/// <param name="Workspace">The Linear workspace the caller named, for display; null when it named none. Not part of the identity: an issue's uuid is unique across workspaces.</param>
public sealed record BoardCardSource(string Kind, string Identity, string? Workspace = null)
{
    /// <summary>The kind of a Linear issue.</summary>
    public const string Linear = "linear";

    /// <summary>The kind of work with no ticket.</summary>
    public const string Local = "local";

    /// <summary>Whether <paramref name="other"/> is the same work: the same kind and identity (the workspace is display only).</summary>
    /// <param name="other">The other source, or null (a card recorded before sources has none, and is the same work as nothing).</param>
    /// <returns>True when both name the same work.</returns>
    public bool Same(BoardCardSource? other) =>
        other is not null && string.Equals(Kind, other.Kind, StringComparison.Ordinal) && string.Equals(Identity, other.Identity, StringComparison.Ordinal);
}
