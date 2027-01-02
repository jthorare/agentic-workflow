namespace Aw.Sindri.Contracts;

/// <summary>A file Jev saw.</summary>
/// <param name="Path">The repo path.</param>
/// <param name="Chars">How many characters of it were shown.</param>
public sealed record PickedFileView(string Path, int Chars);
