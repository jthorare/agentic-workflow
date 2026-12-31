namespace Aw.Sindri.Contracts.Boards;

/// <summary>One thing a card is linked to.</summary>
/// <param name="Kind">'pr', 'run', 'session', 'branch' or 'evidence'.</param>
/// <param name="Reference">What it is linked to: 'owner/name#42' for a pull request.</param>
public sealed record CardLinkView(string Kind, string Reference);
