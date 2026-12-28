using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Missions;

/// <summary>One stage of a mission and the stages it needs.</summary>
/// <param name="Id">The stage.</param>
/// <param name="Deps">The stages it needs.</param>
public sealed record StageDeps(StageId Id, IReadOnlyList<StageId> Deps);
