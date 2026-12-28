namespace Aw.Sindri.Features.Boards;

/// <summary>What the report did.</summary>
/// <param name="Card">The card.</param>
/// <param name="Line">The card's line now.</param>
public sealed record FinishColumnSkillResponse(string Card, string Line);
