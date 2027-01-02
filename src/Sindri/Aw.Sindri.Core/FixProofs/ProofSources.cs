namespace Aw.Sindri.Core.FixProofs;

/// <summary>Where a pack came from, as <see cref="FixProof.Provenance"/> names it.</summary>
public static class ProofSources
{
    /// <summary>What every proof Sindri vouches for starts with.</summary>
    public const string Prefix = "sindri:";

    /// <summary>The start of the name of a run of the board's own proof command.</summary>
    public const string RunName = "run-";

    /// <summary>The start of the name of a pack the owner handed in and vouched for.</summary>
    public const string OwnerName = "owner-";

    /// <summary>What stands for a proof on a card the owner exempted.</summary>
    public const string OwnerExempt = Prefix + "owner-exempt";

    /// <summary>Whether Sindri ran the board's own command for this proof.</summary>
    /// <param name="provenance">The proof's source.</param>
    /// <returns>True for a run of the board's command.</returns>
    public static bool IsBoardRun(string? provenance) => provenance?.StartsWith(Prefix + RunName, StringComparison.Ordinal) == true;
}
