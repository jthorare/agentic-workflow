namespace Aw.Sindri.Core.PublicText;

/// <summary>One line that would become public.</summary>
/// <param name="Source">Where it stands: a file, a commit, a field.</param>
/// <param name="Line">Its line number there.</param>
/// <param name="Text">The line.</param>
/// <param name="Kind">What it belongs to.</param>
public sealed record PublicLine(string Source, int Line, string Text, PublicTextKind Kind);
