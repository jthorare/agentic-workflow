using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.GetWorkshopXray;

/// <summary>Reads correlated proxy traffic and OTLP X-Ray traces for one workshop run.</summary>
/// <param name="Run">The run's id.</param>
internal sealed record GetWorkshopXrayRequest(string Run) : IQuery<GetWorkshopXrayResponse>;
