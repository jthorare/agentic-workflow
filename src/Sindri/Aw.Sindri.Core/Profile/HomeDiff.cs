using System.Globalization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'home:' key paths a profile sets, for 'profile approve' to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class HomeDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(HomeSettings? home) =>
        (home?.Rank?.Weights ?? new Dictionary<string, int>(StringComparer.Ordinal)).Select(static p => ($"home.rank.weights.{p.Key}", p.Value.ToString(CultureInfo.InvariantCulture)));
}
