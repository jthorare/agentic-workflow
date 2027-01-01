using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.GetWorkshopBootstrap;

/// <summary>Reads the owner-only proxy cookie bootstrap handoff for one workshop run.</summary>
/// <param name="Run">The run's id.</param>
internal sealed record GetWorkshopBootstrapRequest(string Run) : IQuery<GetWorkshopBootstrapResponse>;
