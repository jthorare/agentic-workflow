using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Similarity;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Features.FindDuplicates;

// One new symbol against the index: rank the clone candidates, read each again at the head, judge the first that holds.
public sealed partial class FindDuplicatesService
{
    private static async ValueTask<Result<DuplicateFinding?>> Match(Pass pass, FreshSymbol fresh, CancellationToken cancellationToken)
    {
        var symbol = fresh.Symbol;
        var minHash = Clones.Signature(symbol.Tokens);
        var probe = new ShapeProbe(symbol.ShapeHash, minHash, Clones.BandKeys(minHash), CodeIndexRules.MinDuplicateTokens);
        var candidates = await pass.Reader.ShapeMatches(probe, cancellationToken).ConfigureAwait(false);
        if (candidates.IsError)
        {
            return candidates.Error;
        }

        var subject = Subject.Of(fresh);
        foreach (var (hit, similarity) in Rank(pass, fresh, candidates.Value))
        {
            var head = await pass.Heads.Get(hit.File, cancellationToken).ConfigureAwait(false);
            if (head.IsError)
            {
                return head.Error;
            }

            if (head.Value is not { } file || file.Find(hit.Ref) is not { } other)
            {
                continue;   // the branch moved, renamed or deleted it: no duplicate
            }

            if (Judge(pass, subject, new Clone(file, other, similarity)) is { } finding)
            {
                return finding;
            }
        }

        return Results.Success<DuplicateFinding?>(value: null);
    }

    /// <summary>Exact matches (similarity 1), then near ones over the threshold, best first; never the symbol itself, another new symbol, a type or generated code.</summary>
    private static IEnumerable<(SymbolHit Hit, double Similarity)> Rank(Pass pass, FreshSymbol fresh, CloneCandidates candidates)
    {
        var exact = candidates.Exact.Select(h => h.Ref).ToHashSet();
        return candidates.Exact.Select(h => (Hit: h, Similarity: 1.0))
            .Concat(candidates.Banded
                .Where(b => !exact.Contains(b.Symbol.Ref))
                .Select(b => (Hit: b.Symbol, Similarity: Clones.Similarity(candidates.SubjectMinHash.Span, b.MinHash.Span)))
                .Where(c => c.Similarity >= CodeIndexRules.NearCloneThreshold))
            .Where(c => c.Hit.Ref != fresh.Ref && !pass.Fresh.Contains(c.Hit.Ref) && IsCallable(c.Hit.Kind) && !DuplicateRules.IsGeneratedPath(c.Hit.File))
            .OrderByDescending(c => c.Similarity)
            .ThenBy(c => c.Hit.Ref.Value, StringComparer.Ordinal)
            .Take(CodeIndexRules.MaxDuplicateCandidates);
    }

    /// <summary>The finding when the two symbols call the same things, else null: the one rule for a match in the index and a match inside the branch.</summary>
    private static DuplicateFinding? Judge(Pass pass, Subject subject, Clone clone)
    {
        var symbol = subject.Fresh.Symbol;
        var theirs = DuplicateJudge.CalledNames(CloneTokenizer.TokenizeLines(clone.File.Text, clone.Symbol.StartLine, clone.Symbol.EndLine), clone.Symbol.Name);
        if (DuplicateJudge.Severity(subject.Kind, clone.Similarity, DuplicateJudge.Overlap(subject.Names, theirs), symbol.Tokens.Count) is not { } severity)
        {
            return null;
        }

        return new DuplicateFinding(
            DuplicateJudge.Slug(symbol.Name, clone.Symbol.Name, pass.Slugs), subject.Fresh.File.Path, symbol.StartLine, symbol.Qualified,
            clone.File.Path, clone.Symbol.StartLine, clone.Symbol.Qualified, Math.Round(clone.Similarity, 3, MidpointRounding.AwayFromZero), subject.Kind, severity);
    }

    /// <summary>One check's shared state: the open index, the head files, the new symbols' refs and the finding keys given out.</summary>
    private sealed record Pass(IIndexReader Reader, HeadFiles Heads, IReadOnlySet<SymbolRef> Fresh, HashSet<string> Slugs);
}
