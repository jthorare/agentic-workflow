namespace Aw.Sindri.Contracts;

/// <summary>The body of POST /sindri/decisions/{id} (Decide): the choice and an optional note; the id is in the route.</summary>
/// <param name="Choice">The option id.</param>
/// <param name="Note">The note, or null.</param>
public sealed record DecideRequest(string Choice, string? Note);
