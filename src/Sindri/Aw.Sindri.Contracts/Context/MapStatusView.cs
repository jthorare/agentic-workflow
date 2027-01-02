using System.Text.Json;

namespace Aw.Sindri.Contracts.Context;

/// <summary>GET /sindri/context/map.</summary>
/// <param name="Version">Version, as served.</param>
/// <param name="Counts">Counts, as served.</param>
/// <param name="Orphaned">Orphaned, as served.</param>
/// <param name="Retained">Retained, as served.</param>
/// <param name="ScopedTo">ScopedTo, as served.</param>
/// <param name="Coverage">Coverage, as served.</param>
/// <param name="Checks">The structure reason the build kept with this map (numbers only, e.g. "structure 41% isolated, limit 30%"); absent for a map that built clean.</param>
/// <param name="RulesOlder">True when the live map was built under older map rules; absent (false) from an older server and for a map that recorded no ruleset.</param>
public sealed record MapStatusView(
    MapVersionInfo Version,
    MapCounts Counts,
    int Orphaned,
    int Retained,
    JsonElement? ScopedTo,
    CoverageView? Coverage = null,
    bool RulesOlder = false,
    string? Checks = null);
