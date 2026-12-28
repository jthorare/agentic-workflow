using System.Globalization;

namespace Aw.Sindri.Core.Launch;

/// <summary>Finds the model of an agent's family in the list the agent gives (L21). No model id is written into Sindri: the family is one word of the id.</summary>
public static class FamilyModel
{
    private const string Orchestrator = "orchestrator";
    private static readonly Comparer<int[]> _versions = Comparer<int[]>.Create(Compare);

    /// <summary>The newest model of <paramref name="family"/>: the highest version, then the strength 'high', else the id without a strength, else the next lower one.</summary>
    /// <param name="models">The agent's own models.</param>
    /// <param name="family">The family's word in the id, or null for an agent that has none.</param>
    /// <returns>The model, or null when the list has none of the family.</returns>
    public static ModelFacts? Newest(IReadOnlyList<ModelFacts> models, string? family)
    {
        ArgumentNullException.ThrowIfNull(models);
        return family is null
            ? null
            : models.Select(static m => (Model: m, Words: Words(m.Slug)))
                .Where(m => m.Words.Contains(family, StringComparer.Ordinal) && !m.Words.Contains(Orchestrator, StringComparer.Ordinal))
                .OrderByDescending(static m => Version(m.Words), _versions)
                .ThenByDescending(static m => Strength(m.Words))
                .Select(static m => m.Model)
                .FirstOrDefault();
    }

    private static string[] Words(string slug) => slug.ToLowerInvariant().Split(['-', '.', '[', ']'], StringSplitOptions.RemoveEmptyEntries);

    // why: a number of four digits or more is a release date, not a version
    private static int[] Version(string[] words) =>
        [.. words.Where(static w => w.Length < 4 && w.All(char.IsAsciiDigit)).Select(static w => int.Parse(w, CultureInfo.InvariantCulture))];

    private static int Strength(string[] words) => words[^1] switch
    {
        "high" => 4,
        "medium" => 2,
        "low" => 1,
        "xhigh" or "max" => 0,   // why: above 'high' costs more than the owner asked for, so it is the last resort
        _ => 3,
    };

    private static int Compare(int[] left, int[] right)
    {
        var differs = left.Zip(right).FirstOrDefault(static p => p.First != p.Second);
        return differs == default ? left.Length.CompareTo(right.Length) : differs.First.CompareTo(differs.Second);
    }
}
