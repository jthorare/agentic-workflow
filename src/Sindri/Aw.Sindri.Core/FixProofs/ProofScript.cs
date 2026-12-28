namespace Aw.Sindri.Core.FixProofs;

/// <summary>What a check may hold. ui-evidence checks its whole shape; this looks only at what a proof needs.</summary>
public static class ProofScript
{
    /// <summary>The longest check, in characters.</summary>
    public const int MaxLength = 64 * 1024;

    /// <summary>What keeps <paramref name="script"/> from being a check.</summary>
    /// <param name="script">A ui-evidence run script.</param>
    /// <returns>The problem in one sentence, or null.</returns>
    public static string? Problem(string? script) => throw new NotSupportedException();
}
