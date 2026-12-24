using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Similarity;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>A new symbol as the judge reads it: whether it sits in a test file and the names it calls.</summary>
/// <param name="Fresh">The new symbol.</param>
/// <param name="Kind">Logic, or test for a test file.</param>
/// <param name="Names">The names it calls or reads as members.</param>
internal sealed record Subject(FreshSymbol Fresh, DuplicateKind Kind, IReadOnlySet<string> Names)
{
    /// <summary>Reads the kind and the called names of a new symbol.</summary>
    /// <param name="fresh">The new symbol.</param>
    /// <returns>The subject.</returns>
    public static Subject Of(FreshSymbol fresh)
    {
        var symbol = fresh.Symbol;
        var names = DuplicateJudge.CalledNames(CloneTokenizer.TokenizeLines(fresh.File.Text, symbol.StartLine, symbol.EndLine), symbol.Name);
        return new Subject(fresh, DuplicateRules.IsTest(fresh.File.Path) ? DuplicateKind.Test : DuplicateKind.Logic, names);
    }
}
