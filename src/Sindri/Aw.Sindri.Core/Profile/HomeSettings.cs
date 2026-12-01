using System.Text.Json.Serialization;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Core.Profile;

/// <summary>The profile's top-level 'home:' block (home spec §4.2). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</summary>
/// <param name="Rank">The 'home.rank' section: how Home orders its rows.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HomeSettings([property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeRankSettings? Rank = null)
{
    /// <summary>The weights Home ranks by: the spec's defaults, with each reason that 'home.rank.weights' names replaced.</summary>
    /// <param name="profile">The live profile, or null when there is none.</param>
    /// <returns>The weights.</returns>
    public static HomeWeights Weights(SindriProfile? profile)
    {
        var set = profile?.Home?.Rank?.Weights;
        if (set is null)
        {
            return HomeWeights.Default;
        }

        var overrides = new Dictionary<HomeKind, int>();
        foreach (var (reason, weight) in set)
        {
            if (HomeKindNames.TryParse(reason, out var kind))
            {
                overrides[kind] = weight;   // why: a reason the checks refused never gets here from an approved profile; one left over is skipped
            }
        }

        return new HomeWeights(overrides);
    }
}
