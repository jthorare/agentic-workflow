using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>
/// The answer to callers and callees (GET /sindri/code-index/callers, /callees): the facade's answer with a coverage per row and for the whole answer
/// (the facade's rule, spec §5.5: partial when any row or the symbol's language is). An empty partial answer says 'none found' in ‘Note’, never 'none'.
/// </summary>
/// <param name="Stamp">Which index answered.</param>
/// <param name="Subject">The symbol asked about.</param>
/// <param name="Coverage">The facade's whole-answer coverage.</param>
/// <param name="Note">A sentence for a reader: how complete the rows are, and 'none found' for an empty partial answer.</param>
/// <param name="Edges">The rows.</param>
/// <param name="UnresolvedCount">Calls of the symbol that resolved to nothing.</param>
/// <param name="Truncated">True when a level had more than were returned.</param>
public sealed record CodeCallsView(
    AnswerStamp Stamp,
    SymbolRef Subject,
    Coverage Coverage,
    string Note,
    IReadOnlyList<CodeCallRow> Edges,
    int UnresolvedCount,
    bool Truncated);
