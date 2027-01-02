namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One rescued card.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Reasons">What the person did, as words.</param>
public sealed record BoardRescuedCard(string Title, IReadOnlyList<string> Reasons);
