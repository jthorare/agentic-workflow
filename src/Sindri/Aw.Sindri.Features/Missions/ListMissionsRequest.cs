using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Missions;

/// <summary>The missions (GET /sindri/missions).</summary>
internal sealed record ListMissionsRequest : IQuery<ListMissionsResponse>;
