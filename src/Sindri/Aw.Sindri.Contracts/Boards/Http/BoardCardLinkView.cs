using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One thing a card is linked to, read from its history.</summary>
/// <param name="Kind">'pr', 'run', 'session', 'branch' or 'evidence'.</param>
/// <param name="Reference">The reference ('owner/name#42').</param>
/// <param name="At">When the card first got it.</param>
/// <param name="From">What made the link, or null.</param>
/// <param name="Primary">Whether it is the card's primary PR now.</param>
public sealed record BoardCardLinkView(string Kind, string Reference, DateTimeOffset At, string? From, bool Primary);
