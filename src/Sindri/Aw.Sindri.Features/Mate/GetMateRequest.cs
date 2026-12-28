using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Reads where the Centralized Mate stands (GET /sindri/mate, 'sindri mate status').</summary>
internal sealed record GetMateRequest : IQuery<MateStatus>;
