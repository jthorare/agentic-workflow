using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Missions;
namespace Aw.Sindri.Features.Missions;

/// <summary>Sets who merges. At most one of <paramref name="Stage"/> and <paramref name="Wave"/>; neither means every stage that has not merged.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
/// <param name="Merge">Who merges.</param>
/// <param name="Stage">One stage, or null.</param>
/// <param name="Wave">One wave, or null.</param>
internal sealed record SetMissionMergeRequest(string Mission, long Version, CardMerge Merge, string? Stage = null, int? Wave = null) : ICommand<MissionResponse>;
