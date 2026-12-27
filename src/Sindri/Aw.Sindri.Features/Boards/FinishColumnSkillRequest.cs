using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>A card's agent says how the skill its column sent ended; the card and the stay come from the caller.</summary>
/// <param name="Skill">The skill, by name.</param>
/// <param name="Outcome">Done, blocked or waiting for an answer.</param>
/// <param name="Note">What it can't do, or what it asks.</param>
public sealed record FinishColumnSkillRequest(string Skill, ColumnReport Outcome, string? Note = null) : ICommand<FinishColumnSkillResponse>;
