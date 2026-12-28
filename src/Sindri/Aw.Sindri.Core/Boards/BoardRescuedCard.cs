namespace Aw.Sindri.Core.Boards;

/// <summary>One rescued card.</summary>
/// <param name="Title">Its title.</param>
/// <param name="Reasons">What the person did, as words.</param>
public sealed record BoardRescuedCard(string Title, IReadOnlyList<string> Reasons);
