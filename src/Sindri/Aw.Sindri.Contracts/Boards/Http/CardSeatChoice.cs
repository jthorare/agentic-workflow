using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One agent a person can choose for a card's next Start (issue 6916).</summary>
/// <param name="Id">The wire id, as 'provider' takes it.</param>
/// <param name="Name">The name on screen.</param>
/// <param name="Picked">Whether Start takes this one when the person chooses nothing.</param>
/// <param name="Missing">Why it can't be picked on this computer ('not installed' or 'not signed in'); null when it can.</param>
public sealed record CardSeatChoice(AgentId Id, string Name, bool Picked, string? Missing = null);
