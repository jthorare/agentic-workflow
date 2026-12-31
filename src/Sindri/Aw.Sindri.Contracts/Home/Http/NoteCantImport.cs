namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>An open task line of the note that an import can't adopt.</summary>
/// <param name="Line">The 1-based line number.</param>
/// <param name="Reason">Why, in a few words (<c>NoteBreakReasons.Brief</c>).</param>
public sealed record NoteCantImport(int Line, string Reason);
