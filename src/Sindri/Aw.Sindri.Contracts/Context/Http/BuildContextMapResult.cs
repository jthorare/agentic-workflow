namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What a build job did, small by design (the job's result is capped at 16 KiB): the draft, how many nodes were proposed and what degraded.</summary>
/// <param name="Repo">The repo the draft is for.</param>
/// <param name="Draft">The draft's version number.</param>
/// <param name="Proposed">How many nodes the build proposed.</param>
/// <param name="Degraded">What degraded, at most 20 lines (no labeling, a cluster pass that failed).</param>
public sealed record BuildContextMapResult(string Repo, int Draft, int Proposed, IReadOnlyList<string> Degraded)
{
    /// <summary>The structure measures as one line of numbers (map structure spec §4.3), on every build; null when the build did not measure.</summary>
    public string? Checks { get; init; }
    /// <summary>The build report's notes (what the concept pass did and could not do), at most 20 lines; empty when there are none.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
    /// <summary>What the build's structure cut replaced (the migration line); null when it replaced nothing.</summary>
    public StructureCounts? Replaced { get; init; }
    /// <summary>How many nodes the build left out because their key looked like a secret (#4842); 0 (and omitted from JSON) when none. Never the keys.</summary>
    public int SecretKeysDropped { get; init; }

    /// <inheritdoc />
    public override string ToString() => "BuildContextMapResult(hidden)";
}
