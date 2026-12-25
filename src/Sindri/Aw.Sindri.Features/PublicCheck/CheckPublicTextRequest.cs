using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Features.PublicCheck;

/// <summary>What to check before it becomes public.</summary>
/// <param name="Repository">A directory inside the clone of this public repo.</param>
/// <param name="Paths">Files and folders.</param>
/// <param name="Lines">Other lines, such as a commit message.</param>
/// <param name="PublicOnly">Skips rule 4, for a computer that did not write the text.</param>
internal sealed record CheckPublicTextRequest(string Repository, IReadOnlyList<string> Paths, IReadOnlyList<PublicLine> Lines, bool PublicOnly = false);
