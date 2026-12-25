using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>Starts a new attempt of a failed stage.</summary>
/// <param name="Mission">The mission's id.</param>
/// <param name="Version">The version the caller saw.</param>
/// <param name="Stage">The stage ('S3').</param>
internal sealed record RetryMissionStageRequest(string Mission, long Version, string Stage) : ICommand<MissionResponse>;
