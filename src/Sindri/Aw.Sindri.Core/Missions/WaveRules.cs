namespace Aw.Sindri.Core.Missions;

/// <summary>One stage of a mission and the stages it needs.</summary>
/// <param name="Id">The stage id, <c>S1</c>, <c>S2</c> and so on.</param>
/// <param name="Deps">The ids of the stages it needs.</param>
public sealed record StageDeps(string Id, IReadOnlyList<string> Deps);

/// <summary>Waves are derived from the stage graph and never stored.</summary>
public static class WaveRules
{
    /// <summary>One plus the longest dependency chain under each stage.</summary>
    /// <param name="stages">An acyclic stage graph that names only its own stages.</param>
    /// <returns>The wave of each stage id.</returns>
    public static IReadOnlyDictionary<string, int> Waves(IReadOnlyList<StageDeps> stages)
    {
        ArgumentNullException.ThrowIfNull(stages);
        var waves = new Dictionary<string, int>(StringComparer.Ordinal);
        var left = stages.ToList();
        while (left.Count > 0)
        {
            var ready = left.Where(s => s.Deps.All(waves.ContainsKey)).ToList();
            if (ready.Count == 0)
            {
                throw new ArgumentException("The stage graph has a cycle or an unknown stage.", nameof(stages));
            }

            // read every wave before writing any, so two ready stages can't count each other
            var next = ready.Select(s => (s.Id, Wave: s.Deps.Select(d => waves[d]).DefaultIfEmpty(0).Max() + 1)).ToList();
            foreach (var (id, wave) in next)
            {
                waves[id] = wave;
            }

            _ = left.RemoveAll(s => waves.ContainsKey(s.Id));
        }

        return waves;
    }
}
