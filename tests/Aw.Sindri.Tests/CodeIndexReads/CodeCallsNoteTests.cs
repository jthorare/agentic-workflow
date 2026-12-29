using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Sindri.Features.CodeIndexReads;

namespace Aw.Sindri.Tests.CodeIndexReads;

/// <summary>A partial answer says why calls may be missing for the subject's language: TypeScript and JavaScript have one note, whoever read the file; other languages are graphify's.</summary>
public sealed class CodeCallsNoteTests
{
    private const string Parsed = "coverage partial: some TypeScript and JavaScript calls are missed, such as JSX tags and generic calls";
    private const string Empty = "none found (coverage partial: some TypeScript and JavaScript calls are missed, such as JSX tags and generic calls)";
    private const string Graph = "none found (coverage partial: graphify keeps one call site per caller and callee pair)";

    [Theory, Trait("Lane", "unit")]
    [InlineData("demo:src/tabs.ts#go", Empty)]
    [InlineData("demo:src/App.jsx#App", Empty)]
    [InlineData("demo:src/a.ts#Tabs.#run", Empty)]
    [InlineData("demo:src/tabs.py#go", Graph)]
    public void An_empty_partial_answer_names_the_reason_of_its_language(string subject, string note)
        => Assert.Equal(note, Note(subject, []));

    [Theory, Trait("Lane", "unit")]
    [InlineData("demo:src/tabs.ts#go", Parsed)]
    [InlineData("demo:src/Worker.cs#Worker.Run", "coverage partial: rows from graphify may miss other call sites")]
    public void A_partial_answer_with_rows_names_the_reason_of_its_language(string subject, string note)
        => Assert.Equal(note, Note(subject, [new CallEdge(1, Other: null, "Log", EdgeKind.Calls, EdgeBasis.Graphify, Confidence.Likely, Line: 14, Candidates: 0, Coverage.Partial)]));

    // The stamp is only passed through to the view.
    private static string Note(string subject, IReadOnlyList<CallEdge> edges)
        => CodeCallsView.From(new CallsAnswer(null!, SymbolRef.From(subject), edges, UnresolvedCount: 0, Truncated: false, Coverage.Partial)).Note;
}
