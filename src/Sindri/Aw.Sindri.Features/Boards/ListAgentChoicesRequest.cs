using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>GET /sindri/agent-choices: the agents a person can pick, with their models (issue 5696).</summary>
internal sealed record ListAgentChoicesRequest : IQuery<ListAgentChoicesResponse>;
