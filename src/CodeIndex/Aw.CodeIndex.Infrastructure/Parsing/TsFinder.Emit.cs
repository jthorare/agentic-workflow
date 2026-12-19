using Aw.CodeIndex.Core.Model;

namespace Aw.CodeIndex.Infrastructure.Parsing;

// Turning a located declaration into a symbol.
internal sealed partial class TsFinder
{
    private TsDecl Declared(Site site, string name, SymbolKind kind, TsFnShape fn) => new()
    {
        Name = name,
        Container = site.Container,
        Kind = kind,
        Start = site.Start,
        Core = site.Core,
        End = Math.Min(fn.End, code.Count - 1),
        HeadEnd = Math.Min(fn.HeadEnd, code.Count - 1),
        ParamsOpen = fn.ParamsOpen,
        BareParam = fn.BareParam,
        Exported = site.Exported,
    };

    private void Add(TsDecl declaration)
    {
        if (_drafts.Count >= limits.MaxSymbols)
        {
            throw new ParseLimitExceededException(SkipReasons.TooManySymbols);
        }

        _drafts.Add(TsDraft.Build(code, declaration));
    }
}
