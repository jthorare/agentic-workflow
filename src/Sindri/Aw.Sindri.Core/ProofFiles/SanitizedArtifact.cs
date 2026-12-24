namespace Aw.Sindri.Core.ProofFiles;

/// <summary>One proof after sanitizing: what may be posted and the digest that names it.</summary>
/// <param name="Name">The file name, cut down to letters, digits, dot, dash, underscore and space.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Content">The sanitized bytes (a PNG unchanged; SVG and HTML as UTF-8 text).</param>
/// <param name="Sha256">The lower-case SHA-256 of <paramref name="Content"/>.</param>
public sealed record SanitizedArtifact(string Name, ArtifactKind Kind, ReadOnlyMemory<byte> Content, string Sha256);
