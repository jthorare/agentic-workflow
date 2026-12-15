using Aw.Context.Core.Lenses;
using Aw.Context.Core.Map;

namespace Aw.Context.Features.ShowMapStatus;

internal sealed record StatusSummary(MapCounts Counts, int Orphaned, IReadOnlyDictionary<string, IReadOnlyList<string>> Paths, LensCoverage? Coverage);
