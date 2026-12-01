using Aw.Context.Core.Engine;
using Aw.Context.Core.Symbols;

namespace Aw.Context.Features.QueryContext;

/// <summary>The code leg of a text query: files of the code index ranked by the question's terms.</summary>
internal sealed class CodeLeg(ICodeSymbolSource source, TimeProvider clock)
{
    internal ValueTask<IReadOnlyList<CodeLegFile>> Find(IReadOnlyList<string> terms, IReadOnlyList<ContextRepo> repos, TimeSpan budget, CancellationToken cancellationToken)
    {
        _ = (source, clock, terms, repos, budget, cancellationToken);   // red stub: no files yet
        return ValueTask.FromResult<IReadOnlyList<CodeLegFile>>([]);
    }
}
