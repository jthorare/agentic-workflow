using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Similarity;

namespace Aw.CodeIndex.Features.FindDuplicates;

// One new symbol against the new symbols before it (issue 5544): logic the branch copies twice is a duplicate even when main holds none of it.
public sealed partial class FindDuplicatesService
{
    private static DuplicateFinding? Inside(Pass pass, List<FreshSymbol> all, int index, List<byte[]> signatures)
    {
        var subject = all[index];
        var symbol = subject.Symbol;
        var own = DuplicateJudge.CalledNames(CloneTokenizer.TokenizeLines(subject.File.Text, symbol.StartLine, symbol.EndLine), symbol.Name);
        var kind = DuplicateRules.IsTest(subject.File.Path) ? DuplicateKind.Test : DuplicateKind.Logic;
        foreach (var (other, similarity) in EarlierClones(all, index, signatures))
        {
            var earlier = other.Symbol;
            var theirs = DuplicateJudge.CalledNames(CloneTokenizer.TokenizeLines(other.File.Text, earlier.StartLine, earlier.EndLine), earlier.Name);
            if (DuplicateJudge.Severity(kind, similarity, DuplicateJudge.Overlap(own, theirs), symbol.Tokens.Count) is { } severity)
            {
                return new DuplicateFinding(
                    DuplicateJudge.Slug(symbol.Name, earlier.Name, pass.Slugs), subject.File.Path, symbol.StartLine, symbol.Qualified,
                    other.File.Path, earlier.StartLine, earlier.Qualified, Math.Round(similarity, 3, MidpointRounding.AwayFromZero), kind, severity);
            }
        }

        return null;
    }

    /// <summary>The new symbols before <paramref name="index"/> with the same shape (similarity 1) or a MinHash at or over the near-clone threshold, best first, then in source order.</summary>
    private static IEnumerable<(FreshSymbol Other, double Similarity)> EarlierClones(List<FreshSymbol> all, int index, List<byte[]> signatures)
        => Enumerable.Range(0, index)
            .Select(j => (Other: all[j], Similarity: Closeness(all[index], all[j], signatures[index], signatures[j]), Order: j))
            .Where(c => c.Similarity >= CodeIndexRules.NearCloneThreshold)
            .OrderByDescending(c => c.Similarity)
            .ThenBy(c => c.Order)
            .Take(CodeIndexRules.MaxDuplicateCandidates)
            .Select(c => (c.Other, c.Similarity));

    private static double Closeness(FreshSymbol subject, FreshSymbol other, byte[] subjectHash, byte[] otherHash)
        => string.Equals(subject.Symbol.ShapeHash, other.Symbol.ShapeHash, StringComparison.Ordinal) ? 1.0 : Clones.Similarity(subjectHash, otherHash);
}
