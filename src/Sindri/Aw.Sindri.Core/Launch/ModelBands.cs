namespace Aw.Sindri.Core.Launch;

/// <summary>Puts an agent's models in order and cuts them into the three bands (model-pick spec §3, "Tiers"). Pure.</summary>
public static class ModelBands
{
    /// <summary>
    /// The models cheapest first with their bands. Order: by <see cref="ModelFacts.Order"/> (or inferred from known Antigravity/effort slug patterns when <see cref="ModelFacts.Order"/> is null), ties and the listed order kept; models with no order go last, in the order given.
    /// With N models, cheap is the first ceil(N/3), strong the last ceil(N/3) and standard what is left between; when nothing is left between, standard is every model.
    /// </summary>
    /// <param name="models">The agent's models in any order.</param>
    /// <returns>The ranked models, cheapest first.</returns>
    public static IReadOnlyList<RankedModel> Rank(IReadOnlyList<ModelFacts> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        // OrderBy is stable, so models with the same place keep the order given
        var resolved = models.Select(static m => (Model: m, Order: m.Order ?? InferredOrder(m.Slug))).ToList();
        var ordered = resolved.Where(static m => m.Order is not null).OrderBy(static m => m.Order).Concat(resolved.Where(static m => m.Order is null)).ToList();
        var count = ordered.Count;
        var third = (count + 2) / 3;
        var hasMiddle = count - (2 * third) > 0;
        var ranked = new List<RankedModel>(count);
        for (var i = 0; i < count; i++)
        {
            var tiers = ModelTier.None;
            tiers |= i < third ? ModelTier.Cheap : ModelTier.None;
            tiers |= i >= count - third ? ModelTier.Strong : ModelTier.None;
            tiers |= !hasMiddle || (i >= third && i < count - third) ? ModelTier.Standard : ModelTier.None;
            ranked.Add(new RankedModel(ordered[i].Model, tiers, Unordered: ordered[i].Order is null));
        }

        return ranked;
    }

    // Per-family order slots: [low, medium, high, xhigh, no-effort], cheapest first.
    private static readonly Dictionary<string, int[]> _familyOrders = new(StringComparer.Ordinal)
    {
        ["haiku"] = [0, 0, 0, 0, 0],
        ["hydrogen"] = [0, 1, 2, 3, 0],
        ["helium"] = [4, 10, 13, 14, 10],
        ["carbon"] = [5, 11, 15, 17, 11],
        ["sonnet"] = [6, 12, 16, 18, 12],
        ["neon"] = [7, 21, 23, 24, 23],
        ["opus"] = [20, 22, 25, 26, 25],
    };

    // Infers a cheapest-first order for unordered slugs from Antigravity / effort-tiered naming (low/hydrogen/helium-low/carbon-low -> cheap; medium/sonnet/carbon/helium-medium -> standard; high/xhigh/opus/neon/orchestrator -> strong).
    private static int? InferredOrder(string slug)
    {
        var tokens = slug.ToLowerInvariant().Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return null;
        }

        if (tokens.Contains("orchestrator", StringComparer.Ordinal))
        {
            return tokens.Contains("neon", StringComparer.Ordinal) ? 27 : 26;
        }

        var effort = EffortOf(tokens[^1]);
        var family = tokens.FirstOrDefault(_familyOrders.ContainsKey);
        return family is not null ? _familyOrders[family][effort >= 0 ? effort : 4] : EffortOnlyOrder(effort);
    }

    private static int EffortOf(string token) => token switch
    {
        "low" => 0,
        "medium" => 1,
        "high" => 2,
        "xhigh" => 3,
        _ => -1,
    };

    private static int? EffortOnlyOrder(int effort) => effort switch
    {
        0 => 8,
        1 => 19,
        2 => 28,
        3 => 29,
        _ => null,
    };
}
