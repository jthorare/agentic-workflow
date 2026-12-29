using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Planning;
using Aw.CodeIndex.Core.Values;

namespace Aw.Sindri.Features.CodeIndexReads;

/// <summary>
/// The answer to callers and callees (GET /sindri/code-index/callers, /callees): the facade's answer with a coverage per row and for the whole answer
/// (the facade's rule, spec §5.5: partial when any row or the symbol's language is). An empty partial answer says 'none found' in <see cref="Note"/>, never 'none'.
/// </summary>
/// <param name="Stamp">Which index answered.</param>
/// <param name="Subject">The symbol asked about.</param>
/// <param name="Coverage">The facade's whole-answer coverage.</param>
/// <param name="Note">A sentence for a reader: how complete the rows are, and 'none found' for an empty partial answer.</param>
/// <param name="Edges">The rows.</param>
/// <param name="UnresolvedCount">Calls of the symbol that resolved to nothing.</param>
/// <param name="Truncated">True when a level had more than were returned.</param>
public sealed record CodeCallsView(AnswerStamp Stamp, SymbolRef Subject, Coverage Coverage, string Note, IReadOnlyList<CodeCallRow> Edges, int UnresolvedCount, bool Truncated)
{
    private const string EcmaScriptMisses = "coverage partial: some TypeScript and JavaScript calls are missed, such as JSX tags and generic calls";

    /// <summary>The view of a facade answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The view.</returns>
    internal static CodeCallsView From(CallsAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var rows = answer.Edges.Select(CodeCallRow.From).ToList();
        return new(answer.Stamp, answer.Subject, answer.Coverage, NoteFor(answer.Coverage, answer.Subject, rows.Count), rows, answer.UnresolvedCount, answer.Truncated);
    }

    private static string NoteFor(Coverage coverage, SymbolRef subject, int rows) => (coverage, rows) switch
    {
        (Coverage.Unavailable, _) => "coverage unavailable: the index does not measure this language",
        (Coverage.Partial, 0) when IsEcmaScript(subject) => $"none found ({EcmaScriptMisses})",
        (Coverage.Partial, 0) => "none found (coverage partial: graphify keeps one call site per caller and callee pair)",
        (Coverage.Partial, _) when IsEcmaScript(subject) => EcmaScriptMisses,
        (Coverage.Partial, _) => "coverage partial: rows from graphify may miss other call sites",
        (_, 0) => "none",
        _ => "coverage full",
    };

    // By the file's language alone: the parser and graphify both write 'repo:path#name', so the ref doesn't say who read the symbol.
    private static bool IsEcmaScript(SymbolRef subject)
    {
        var value = subject.Value;
        var from = value.IndexOf(':', StringComparison.Ordinal) + 1;
        var hash = value.IndexOf('#', StringComparison.Ordinal);
        var language = LanguageTable.Of(value[from..hash]);
        return string.Equals(language, "typescript", StringComparison.Ordinal) || string.Equals(language, "javascript", StringComparison.Ordinal);
    }
}
