namespace Aw.Sindri.Ui.Api.CodeIndex;

/// <summary>A symbol in a code-index answer, as far as the app reads it.</summary>
/// <param name="Ref">Its ref ('repo:path#name').</param>
/// <param name="Name">The simple name.</param>
/// <param name="File">The file's repo-relative path.</param>
/// <param name="StartLine">The first line.</param>
internal sealed record CodeSymbolHit(string Ref, string Name, string File, int StartLine);
