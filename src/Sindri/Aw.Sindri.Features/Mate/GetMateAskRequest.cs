using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads one card-agent question to the home Mate and its answer (GET /sindri/mate/asks/{id}, issue 6109).</summary>
internal sealed record GetMateAskRequest(string Id) : IQuery<MateAskView>;
