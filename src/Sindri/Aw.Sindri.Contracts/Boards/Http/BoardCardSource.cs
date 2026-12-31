using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>
/// What a card stands for (issue 5247): the identity its id is derived from, so every delivery about the same work lands on the same card. A Linear issue is named by its
/// immutable id, never by its key ('AW-12' changes when the issue moves teams). Work with no ticket gets a local id minted once from the caller's key.
/// </summary>
/// <param name="Kind">'linear' or 'local' (<c>Linear</c>, <c>Local</c>).</param>
/// <param name="Identity">The Linear issue's uuid, in lower case; or the local id, 'loc_' and 32 hex digits (named Identity because a raw string id may not sit in a public signature, AW1001).</param>
/// <param name="Workspace">The Linear workspace the caller named, for display; null when it named none. Not part of the identity: an issue's uuid is unique across workspaces.</param>
public sealed record BoardCardSource(string Kind, string Identity, string? Workspace = null);
