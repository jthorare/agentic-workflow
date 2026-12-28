using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>One stage as a checked packet describes it.</summary>
/// <param name="Id">The stage.</param>
/// <param name="Deps">The stages it needs.</param>
/// <param name="CardText">The stage card, as written.</param>
/// <param name="MergeSuggest">The packet's suggestion; it never sets the switch.</param>
public sealed record PlanStage(StageId Id, IReadOnlyList<StageId> Deps, string CardText, string MergeSuggest);
