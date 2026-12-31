namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>
/// POST /sindri/context/map/checks: the structure measures of a map and the five largest offenders (map structure spec §4.3). Human-only: the output lists feature keys.
/// <c>MapChecksSource.Build</c> extracts in memory with no model call, saves nothing and holds a heavy-job slot while it reads.
/// </summary>
/// <param name="Source">The current map, the open draft, or the map a build would save.</param>
public sealed record CheckContextMapStructureRequest(MapChecksSource Source = MapChecksSource.Current);
