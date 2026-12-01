namespace Aw.Context.Core.Concepts;

/// <summary>The numbers behind the overlap rule (#2975).</summary>
/// <param name="MinSharedTerms">Shared terms two concepts need before term overlap counts.</param>
/// <param name="TermShare">The share of the smaller term set the shared terms must reach (0 to 1).</param>
/// <param name="MinCodeFiles">Code files each concept needs before file overlap counts.</param>
/// <param name="CodeShare">The share of the smaller code-file set the shared files must reach (0 to 1).</param>
public sealed record ConceptOverlapRules(int MinSharedTerms, double TermShare, int MinCodeFiles, double CodeShare)
{
    /// <summary>3 shared terms and 60% of the smaller term set, or 50% of the smaller code-file set with 3 files each.</summary>
    public static ConceptOverlapRules Default { get; } = new(MinSharedTerms: 3, TermShare: 0.6, MinCodeFiles: 3, CodeShare: 0.5);
}
