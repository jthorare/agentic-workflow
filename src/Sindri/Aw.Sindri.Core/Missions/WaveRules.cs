namespace Aw.Sindri.Core.Missions;

/// <summary>One stage of a mission and the stages it needs.</summary>
/// <param name="Id">The stage id, <c>S1</c>, <c>S2</c> and so on.</param>
/// <param name="Deps">The ids of the stages it needs.</param>
internal sealed record StageDeps(string Id, IReadOnlyList<string> Deps);

/// <summary>Waves are derived from the stage graph and never stored.</summary>
internal static class WaveRules
{
    /// <summary>One plus the longest dependency chain under each stage.</summary>
    /// <param name="stages">An acyclic stage graph.</param>
    /// <returns>The wave of each stage id.</returns>
    internal static IReadOnlyDictionary<string, int> Waves(IReadOnlyList<StageDeps> stages) => throw new NotSupportedException();
}
