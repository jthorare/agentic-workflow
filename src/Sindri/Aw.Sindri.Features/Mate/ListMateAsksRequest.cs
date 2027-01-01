using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Mate;

/// <summary>Lists open card-agent questions waiting on the home Mate (GET /sindri/mate/asks).</summary>
internal sealed record ListMateAsksRequest() : IQuery<MateAskView[]>;
