using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads the newest agents that ended together and can come back (GET /sindri/agents/ended-together, issue 7063); it starts nothing.</summary>
public sealed record GetEndedAgentsRequest : IQuery<GetEndedAgentsResponse>;
